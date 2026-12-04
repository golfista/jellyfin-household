using Jellyfin.Plugin.Household.Configuration;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.Household;

/// <summary>
/// Household: linked Jellyfin accounts with a Netflix-style profile picker. Every account keeps its own login; members
/// switch to each other's profiles without passwords (optional 4-digit PINs).
/// Separate from Sampler, which reads households for household-aware recommendations when both are loaded.
/// </summary>
public class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    public const string PluginGuid = "77b3f852-ba1f-457e-b489-5ae6c15bd790";

    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
        Instance = this;
        DataFolder = Path.Combine(applicationPaths.DataPath, "household");
        Directory.CreateDirectory(DataFolder);
    }

    public static Plugin? Instance { get; private set; }

    /// <summary>Folder holding household.db.</summary>
    public string DataFolder { get; }

    public override string Name => "Household";

    public override Guid Id => Guid.Parse(PluginGuid);

    public override string Description => "Linked accounts with a profile picker: each person keeps their own login, optional PINs.";

    public IEnumerable<PluginPageInfo> GetPages()
    {
        yield return new PluginPageInfo
        {
            Name = "household",
            EmbeddedResourcePath = GetType().Namespace + ".Configuration.configPage.html",
            EnableInMainMenu = true,
            DisplayName = "Household",
            MenuIcon = "groups",
        };
    }
}
