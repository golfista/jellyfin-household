using System.Runtime.Loader;
using System.Text.RegularExpressions;
using Jellyfin.Plugin.Household.Data;
using MediaBrowser.Common.Net;
using MediaBrowser.Controller.Configuration;
using MediaBrowser.Model.Tasks;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json.Linq;

namespace Jellyfin.Plugin.Household.Startup;

/// <summary>Payload File Transformation hands to the callback.</summary>
public sealed class HouseholdTransformPayload
{
    [System.Text.Json.Serialization.JsonPropertyName("contents")]
    [Newtonsoft.Json.JsonProperty("contents")]
    public string? Contents { get; set; }
}

/// <summary>Adds the Household web script to index.html (File Transformation calls this by reflection).</summary>
public static class HouseholdTransforms
{
    private const string Marker = "plugin=\"Household\"";

    public static string BaseUrl { get; set; } = string.Empty;

    public static string IndexHtml(HouseholdTransformPayload payload)
    {
        var html = payload.Contents ?? string.Empty;
        if (html.Contains(Marker, StringComparison.Ordinal))
        {
            return html;
        }

        var tag = $"<script {Marker} src=\"{BaseUrl}/household/web/household.js?v={Plugin.Instance?.Version}\" defer></script>";
        html = Regex.Replace(html, "(</body>)", tag + "$1", RegexOptions.IgnoreCase);
        // 0.7.14: the gate runs in <head>, before jellyfin-web starts, so not one frame of the last profile shows.
        return Regex.Replace(html, "(</head>)", Gate + "$1", RegexOptions.IgnoreCase);
    }

    /// <summary>
    /// Owner, Dec 2 2026: the last profile's Home (even a PIN profile's) showed for a moment before the picker. household.js
    /// starts after jellyfin-web's bundle, too late. This tiny inline check runs while the page head is parsed: when this
    /// browser knows the server needs the picker (household.gate, written by household.js) and the remembered pick has run
    /// out, it hides the page until household.js opens the picker or finds none is needed (12 s fallback).
    /// </summary>
    private const string Gate =
        "<style>html.hh-gate,html.hh-gate body{background:#0b0b0d!important}html.hh-gate body>*:not(.hh-ov){visibility:hidden!important}</style>"
        // 0.9.3 (owner: "on the picker it should be like signed out, but not at the same time"): when the picker is due, the
        // profile's token moves to household.away before jellyfin-web starts, so jellyfin-web runs signed out behind the picker.
        // cantvAuto=1 keeps cantv-auto.js (runs next, in <body>) from starting a silent cantv sign-in meanwhile.
        + "<script>(function(){try{"
        + "var ls=localStorage,d=document.documentElement,J=JSON.parse;"
        + "function cover(){d.classList.add('hh-gate');setTimeout(function(){d.classList.remove('hh-gate');},12000);try{sessionStorage.setItem('cantvAuto','1');}catch(e){}}"
        + "var c=J(ls.getItem('jellyfin_credentials')||'null');if(!c||!c.Servers)return;"
        + "var aw=J(ls.getItem('household.away')||'null')||{};"
        // 0.9.5: a picked profile (r:1) is handed to jellyfin-web here, before its code runs
        + "var back=false;c.Servers.forEach(function(s){var a=s&&aw[s.Id];if(a&&a.r){s.AccessToken=a.t;s.UserId=a.u;delete aw[s.Id];back=true;}});"
        + "if(back){ls.setItem('jellyfin_credentials',JSON.stringify(c));if(Object.keys(aw).length)ls.setItem('household.away',JSON.stringify(aw));else ls.removeItem('household.away');"
        + "if(!/^#\\/home/.test(location.hash))history.replaceState(null,'',location.pathname+location.search+'#/home');return;}"
        + "if(c.Servers.some(function(s){return s&&aw[s.Id]&&!s.AccessToken;})){cover();return;}"
        + "if(/^#\\/(login|selectserver|startup|household\\/join)/.test(location.hash))return;"
        + "var g=J(ls.getItem('household.gate')||'null');if(!g)return;"
        + "var no=false;try{no=!!sessionStorage.getItem('household.noAway');}catch(e){}"
        + "var moved=false;c.Servers.forEach(function(s){if(!s||!s.Id||!s.AccessToken||!s.UserId||!g[s.Id])return;"
        + "var pk=J(ls.getItem('household.pick.'+s.Id)||'null'),h=typeof g[s.Id].h==='number'?g[s.Id].h:24;"
        + "if(pk&&pk.u===String(s.UserId).replace(/-/g,'')&&Date.now()-pk.at<h*36e5)return;"
        + "if(no){moved=true;return;}aw[s.Id]={t:s.AccessToken,u:s.UserId};s.AccessToken=null;moved=true;});"
        + "if(moved&&no){d.classList.add('hh-gate');setTimeout(function(){d.classList.remove('hh-gate');},12000);return;}"
        + "if(moved){ls.setItem('household.away',JSON.stringify(aw));ls.setItem('jellyfin_credentials',JSON.stringify(c));cover();}"
        + "}catch(e){}})();</script>";
}

/// <summary>At server start: run the DB migrations and register the index.html transform.</summary>
public sealed class HouseholdStartup : IScheduledTask
{
    private static readonly Guid TransformId = Guid.Parse("5bfbddef-9549-4b0f-b7b5-949c2e70ae0c");
    private readonly ILogger<HouseholdStartup> _logger;
    private readonly IServerConfigurationManager _config;
    private readonly HouseholdDb _db;

    public HouseholdStartup(ILogger<HouseholdStartup> logger, IServerConfigurationManager config, HouseholdDb db)
    {
        _logger = logger;
        _config = config;
        _db = db;
    }

    public string Name => "Household startup";

    public string Key => "Jellyfin.Plugin.Household.Startup";

    public string Description => "Adds the Household profile picker to the web client.";

    public string Category => "Startup Services";

    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers()
    {
        yield return new TaskTriggerInfo { Type = TaskTriggerInfoType.StartupTrigger };
    }

    public Task ExecuteAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        var baseUrl = _config.GetNetworkConfiguration().BaseUrl?.Trim().Trim('/') ?? string.Empty;
        HouseholdTransforms.BaseUrl = baseUrl.Length > 0 ? "/" + baseUrl : string.Empty;

        using (_db.Open())
        {
        }

        var ft = AssemblyLoadContext.All.SelectMany(x => x.Assemblies).FirstOrDefault(a => a.FullName?.Contains(".FileTransformation", StringComparison.Ordinal) ?? false);
        var ftInterface = ft?.GetType("Jellyfin.Plugin.FileTransformation.PluginInterface");
        if (ftInterface is null)
        {
            _logger.LogWarning("[household] File Transformation plugin not found: the profile picker won't be added to the web client");
            return Task.CompletedTask;
        }

        var payload = new JObject
        {
            ["id"] = TransformId.ToString(),
            ["fileNamePattern"] = "index.html",
            ["callbackAssembly"] = typeof(HouseholdTransforms).Assembly.FullName,
            ["callbackClass"] = typeof(HouseholdTransforms).FullName,
            ["callbackMethod"] = nameof(HouseholdTransforms.IndexHtml),
        };
        ftInterface.GetMethod("RegisterTransformation")?.Invoke(null, [payload]);
        _logger.LogInformation("[household] index.html transform registered");
        return Task.CompletedTask;
    }
}
