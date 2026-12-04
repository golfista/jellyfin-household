using System.Security.Cryptography;
using System.Text.Json;
using MediaBrowser.Controller;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Household.Services;

/// <summary>
/// Preset profile pictures in collections (owner, Dec 2 2026; 0.7.9), straight from a folder:
/// - every subfolder of the pictures folder (admin setting AvatarFolder, default {DataPath}/household/avatars) is a
///   collection named after the folder; JPEG/PNG/WebP files dropped in are picked up by themselves (rescanned every 15 s);
/// - Settings only adds what a folder can't say: a nicer name, "used for new profiles", and the order (avatars.json in the
///   plugin's data folder); uploads from Settings are written into the folder, "Delete" removes the file;
/// - "Default" starts with the 5 bundled faces, is used for new profiles until switched off, and can't be deleted;
/// - a new created profile gets a random picture from the collections used for new profiles, avoiding pictures its
///   household already shows; members pick any preset from rows (one per collection) on a profile's page.
/// Pictures are server art, nothing about any person.
/// </summary>
public sealed class AvatarLibrary
{
    public const int MaxBytes = 2 * 1024 * 1024;
    public const string DefaultFolder = "Default";
    private const int MaxPerCollection = 300;
    private static readonly TimeSpan ScanTtl = TimeSpan.FromSeconds(15);
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private readonly string _dataDir;
    private readonly ILogger<AvatarLibrary> _log;
    private readonly object _lock = new();
    private readonly Dictionary<string, (DateTime Mtime, string Hash)> _hashes = new(StringComparer.Ordinal);
    private (DateTime At, string Root, List<Coll> Colls)? _scan;
    private Meta? _meta;

    public AvatarLibrary(IServerApplicationPaths paths, ILogger<AvatarLibrary> log)
    {
        _dataDir = Path.Combine(paths.DataPath, "household");
        _log = log;
    }

    /// <summary>Settings for one folder (by folder name).</summary>
    public sealed class FolderMeta
    {
        public string? Name { get; set; }

        public bool? Defaults { get; set; }

        public int Order { get; set; } = int.MaxValue;
    }

    public sealed class Meta
    {
        public Dictionary<string, FolderMeta> Folders { get; set; } = new(StringComparer.Ordinal);
    }

    private sealed record Pic(string File, DateTime Mtime);

    private sealed record Coll(string Folder, string Name, bool Defaults, List<Pic> Pics);

    /// <summary>The pictures folder (admin setting, else the data folder's).</summary>
    public string Root
    {
        get
        {
            var cfg = Plugin.Instance?.Configuration.AvatarFolder;
            return string.IsNullOrWhiteSpace(cfg) ? Path.Combine(_dataDir, "avatars") : cfg.Trim();
        }
    }

    // ------------------------------------------------------------------ reading

    /// <summary>Every collection with its pictures, in display order. URLs are relative to the server and carry the file's mtime.</summary>
    public object List(bool admin = false) => Scan().Select(c => (object)new
    {
        id = c.Folder,
        name = c.Name,
        folder = admin ? c.Folder : null,
        defaults = c.Defaults,
        builtin = c.Folder == DefaultFolder,
        images = c.Pics.Select(p => new
        {
            id = c.Folder + "/" + p.File,
            url = "household/avatars/" + Uri.EscapeDataString(c.Folder) + "/" + Uri.EscapeDataString(p.File) + "?v=" + p.Mtime.Ticks.ToString("x", System.Globalization.CultureInfo.InvariantCulture),
        }).ToList(),
    }).ToList();

    /// <summary>The path of a picture the library lists (a direct child of a collection folder), else null.</summary>
    public (string Path, string Mime)? Find(string folder, string file)
    {
        var c = Scan().FirstOrDefault(x => x.Folder == folder);
        if (c is null || !c.Pics.Any(p => p.File == file))
        {
            return null;
        }

        var path = Path.Combine(Root, c.Folder, file);
        return File.Exists(path) ? (path, MimeOf(file)) : null;
    }

    /// <summary>The bytes of a preset ("folder/file"), or null.</summary>
    public byte[]? Bytes(string? preset)
    {
        var parts = (preset ?? string.Empty).Split('/', 2);
        return parts.Length == 2 && Find(parts[0], parts[1]) is { } f ? File.ReadAllBytes(f.Path) : null;
    }

    /// <summary>A random picture from the collections used for new profiles, preferring content not in <paramref name="takenHashes"/>.</summary>
    public byte[]? RandomDefault(ISet<string> takenHashes)
    {
        var pool = Scan().Where(c => c.Defaults).SelectMany(c => c.Pics.Select(p => Path.Combine(Root, c.Folder, p.File))).ToList();
        if (pool.Count == 0)
        {
            return null;
        }

        var fresh = pool.Where(p => !takenHashes.Contains(HashOf(p) ?? string.Empty)).ToList();
        var from = fresh.Count > 0 ? fresh : pool;
        var pick = from[RandomNumberGenerator.GetInt32(from.Count)];
        return File.Exists(pick) ? File.ReadAllBytes(pick) : null;
    }

    public static string Sha(byte[] b) => Convert.ToHexString(SHA256.HashData(b));

    private string? HashOf(string path)
    {
        try
        {
            var mt = File.GetLastWriteTimeUtc(path);
            lock (_hashes)
            {
                if (_hashes.TryGetValue(path, out var h) && h.Mtime == mt)
                {
                    return h.Hash;
                }
            }

            var hash = Sha(File.ReadAllBytes(path));
            lock (_hashes)
            {
                _hashes[path] = (mt, hash);
            }

            return hash;
        }
        catch (Exception)
        {
            return null;
        }
    }

    // ------------------------------------------------------------------ admin (Settings)

    /// <summary>A new collection = a new subfolder (its folder name is the name typed, made safe).</summary>
    public object Create(string? name)
    {
        var shown = CleanName(name);
        var folder = new string(shown.Where(c => !Path.GetInvalidFileNameChars().Contains(c) && c != '/' && c != '\\').ToArray()).Trim().TrimEnd('.');
        if (folder.Length == 0 || folder.StartsWith('.'))
        {
            throw new ApiException(400, "validation", "pick another name");
        }

        lock (_lock)
        {
            var path = Path.Combine(Root, folder);
            if (Directory.Exists(path))
            {
                throw new ApiException(409, "exists", "a collection with that folder name already exists");
            }

            Directory.CreateDirectory(path);
            var m = LoadMeta();
            m.Folders[folder] = new FolderMeta { Name = shown == folder ? null : shown, Order = NextOrder(m) };
            SaveMeta(m);
            _scan = null;
        }

        return new { id = folder };
    }

    /// <summary>Nicer name (empty = the folder name), used for new profiles, and order (move -1/+1).</summary>
    public void Update(string id, string? name, bool? defaults, int? move)
    {
        lock (_lock)
        {
            var colls = ScanLocked();
            var c = colls.FirstOrDefault(x => x.Folder == id) ?? throw new ApiException(404, "not_found", "no such collection");
            var m = LoadMeta();
            // Pin every folder's current position, so moves are stable even for folders never edited.
            for (var i = 0; i < colls.Count; i++)
            {
                Of(m, colls[i].Folder).Order = i;
            }

            var fm = Of(m, c.Folder);
            if (name is not null)
            {
                var n = new string(name.Where(ch => !char.IsControl(ch)).ToArray()).Trim();
                fm.Name = n.Length == 0 || n == c.Folder ? null : (n.Length > 40 ? n[..40] : n);
            }

            if (defaults is bool d)
            {
                fm.Defaults = d;
            }

            if (move is int mv && mv != 0)
            {
                var i = colls.IndexOf(c);
                var j = Math.Clamp(i + Math.Sign(mv), 0, colls.Count - 1);
                if (j != i)
                {
                    var other = Of(m, colls[j].Folder);
                    (fm.Order, other.Order) = (other.Order, fm.Order);
                }
            }

            SaveMeta(m);
            _scan = null;
        }
    }

    /// <summary>Deletes a collection's folder and its pictures (never "Default", never a folder with subfolders).</summary>
    public void Delete(string id)
    {
        lock (_lock)
        {
            var c = ScanLocked().FirstOrDefault(x => x.Folder == id) ?? throw new ApiException(404, "not_found", "no such collection");
            if (c.Folder == DefaultFolder)
            {
                throw new ApiException(409, "builtin", "the Default collection can't be deleted (its pictures can)");
            }

            var path = Path.Combine(Root, c.Folder);
            if (Directory.EnumerateDirectories(path).Any())
            {
                throw new ApiException(409, "has_folders", "that folder has folders inside; remove them on the server first");
            }

            Directory.Delete(path, true);
            var m = LoadMeta();
            m.Folders.Remove(c.Folder);
            SaveMeta(m);
            _scan = null;
        }
    }

    public object AddImage(string id, string? base64)
    {
        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(base64 ?? string.Empty);
        }
        catch (FormatException)
        {
            throw new ApiException(422, "bad_image", "the picture isn't valid base64");
        }

        if (bytes.Length == 0 || bytes.Length > MaxBytes)
        {
            throw new ApiException(422, "bad_image", "the picture must be under 2 MB");
        }

        var ext = ExtOf(bytes) ?? throw new ApiException(422, "bad_image", "only JPEG, PNG or WebP");
        lock (_lock)
        {
            var c = ScanLocked().FirstOrDefault(x => x.Folder == id) ?? throw new ApiException(404, "not_found", "no such collection");
            if (c.Pics.Count >= MaxPerCollection)
            {
                throw new ApiException(409, "too_many", "at most " + MaxPerCollection + " pictures per collection");
            }

            var file = "upload-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(5)).ToLowerInvariant() + ext;
            File.WriteAllBytes(Path.Combine(Root, c.Folder, file), bytes);
            _scan = null;
            return new { id = c.Folder + "/" + file };
        }
    }

    public void RemoveImage(string id, string file)
    {
        lock (_lock)
        {
            if (Find(id, file) is not { } f)
            {
                throw new ApiException(404, "not_found", "no such picture");
            }

            File.Delete(f.Path);
            _scan = null;
        }
    }

    // ------------------------------------------------------------------ scanning

    private List<Coll> Scan()
    {
        lock (_lock)
        {
            return ScanLocked();
        }
    }

    private List<Coll> ScanLocked()
    {
        var root = Root;
        if (_scan is { } s && s.Root == root && DateTime.UtcNow - s.At < ScanTtl)
        {
            return s.Colls;
        }

        var colls = new List<Coll>();
        try
        {
            SeedIfNew(root);
            var m = LoadMeta();
            var rootFull = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);
            foreach (var dir in Directory.EnumerateDirectories(root))
            {
                var folder = Path.GetFileName(dir);
                // Hidden folders and anything that resolves outside the root (links) are skipped.
                if (string.IsNullOrEmpty(folder) || folder.StartsWith('.') || folder.Contains('/', StringComparison.Ordinal)
                    || !string.Equals(Path.GetDirectoryName(Path.GetFullPath(dir)), rootFull, StringComparison.Ordinal)
                    || new DirectoryInfo(dir).LinkTarget is not null)
                {
                    continue;
                }

                var pics = Directory.EnumerateFiles(dir)
                    .Select(f => new FileInfo(f))
                    .Where(f => !f.Name.StartsWith('.') && MimeOf(f.Name) != null && f.Length > 0 && f.Length <= MaxBytes && f.LinkTarget is null)
                    .OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
                    .Take(MaxPerCollection)
                    .Select(f => new Pic(f.Name, f.LastWriteTimeUtc))
                    .ToList();
                var fm = m.Folders.GetValueOrDefault(folder);
                colls.Add(new Coll(folder, string.IsNullOrWhiteSpace(fm?.Name) ? folder : fm!.Name!, fm?.Defaults ?? folder == DefaultFolder, pics));
            }

            colls = colls.OrderBy(c => m.Folders.GetValueOrDefault(c.Folder)?.Order ?? int.MaxValue)
                .ThenBy(c => c.Folder == DefaultFolder ? 0 : 1)
                .ThenBy(c => c.Folder, StringComparer.OrdinalIgnoreCase).ToList();
        }
        catch (Exception e)
        {
            _log.LogWarning("[household] couldn't read the pictures folder ({Type})", e.GetType().Name);
        }

        _scan = (DateTime.UtcNow, root, colls);
        return colls;
    }

    /// <summary>First run: the pictures folder with "Default" holding the 5 bundled faces.</summary>
    private void SeedIfNew(string root)
    {
        if (Directory.Exists(root))
        {
            return;
        }

        var def = Path.Combine(root, DefaultFolder);
        Directory.CreateDirectory(def);
        for (var i = 1; i <= 5; i++)
        {
            var name = "avatar" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".png";
            using var r = typeof(Plugin).Assembly.GetManifestResourceStream("Jellyfin.Plugin.Household.Web.avatars." + name);
            if (r is null)
            {
                continue;
            }

            using var f = File.Create(Path.Combine(def, name));
            r.CopyTo(f);
        }
    }

    private Meta LoadMeta()
    {
        if (_meta is not null)
        {
            return _meta;
        }

        try
        {
            var p = Path.Combine(_dataDir, "avatars.json");
            if (File.Exists(p))
            {
                var m = JsonSerializer.Deserialize<Meta>(File.ReadAllText(p), JsonOpts) ?? new Meta();
                m.Folders = new Dictionary<string, FolderMeta>(m.Folders, StringComparer.Ordinal);
                return _meta = m;
            }
        }
        catch (Exception e)
        {
            _log.LogWarning("[household] couldn't read the picture settings ({Type})", e.GetType().Name);
        }

        return _meta = new Meta();
    }

    private void SaveMeta(Meta m)
    {
        Directory.CreateDirectory(_dataDir);
        var p = Path.Combine(_dataDir, "avatars.json");
        File.WriteAllText(p + ".tmp", JsonSerializer.Serialize(m, JsonOpts));
        File.Move(p + ".tmp", p, true);
        _meta = m;
    }

    private static FolderMeta Of(Meta m, string folder)
    {
        if (!m.Folders.TryGetValue(folder, out var fm))
        {
            fm = new FolderMeta();
            m.Folders[folder] = fm;
        }

        return fm;
    }

    private static int NextOrder(Meta m) => m.Folders.Values.Where(f => f.Order != int.MaxValue).Select(f => f.Order + 1).DefaultIfEmpty(0).Max();

    private static string CleanName(string? name)
    {
        var n = new string((name ?? string.Empty).Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (n.Length == 0)
        {
            throw new ApiException(400, "validation", "a name is required");
        }

        return n.Length > 40 ? n[..40] : n;
    }

    private static string? MimeOf(string f) => Path.GetExtension(f).ToLowerInvariant() switch
    {
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".webp" => "image/webp",
        _ => null,
    };

    private static string? ExtOf(byte[] b)
        => b.Length > 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF ? ".jpg"
        : b.Length > 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47 ? ".png"
        : b.Length > 12 && b[0] == 'R' && b[1] == 'I' && b[2] == 'F' && b[3] == 'F' && b[8] == 'W' && b[9] == 'E' && b[10] == 'B' && b[11] == 'P' ? ".webp"
        : null;
}
