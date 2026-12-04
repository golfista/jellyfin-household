using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.Household.Configuration;

public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>Wrong PINs before a profile locks.</summary>
    public int PinTries { get; set; } = 5;

    /// <summary>How long a locked profile stays locked (minutes).</summary>
    public int PinLockMinutes { get; set; } = 15;

    /// <summary>Invites expire after this many days.</summary>
    public int InviteDays { get; set; } = 7;

    /// <summary>Website: how long a computer keeps the picked profile before the picker shows again (owner, Dec 1 2026: 24 h).</summary>
    public int WebRememberHours { get; set; } = 24;

    /// <summary>
    /// Anyone may create or join a household. Off until cantv.us has published the policy wording (Dec 1 2026): while off,
    /// only server admins create households (dashboard), and only existing members see the picker.
    /// </summary>
    public bool OpenToEveryone { get; set; }

    /// <summary>Profiles per household, linked accounts and created profiles together (owner, Dec 1 2026: admin setting, default 10).</summary>
    public int MaxProfiles { get; set; } = 10;

    /// <summary>
    /// Preset profile pictures (0.7.9, owner Dec 2 2026): every subfolder is a collection named after the folder, and pictures
    /// dropped in are picked up by themselves. Empty = {DataPath}/household/avatars.
    /// </summary>
    public string AvatarFolder { get; set; } = string.Empty;

    /// <summary>
    /// Merging households (0.8.0, owner Dec 2 2026). Off until cantv.us has published the merge wording (8 languages);
    /// while off, the merge routes answer 403 merge_off and the web hides every merge control.
    /// </summary>
    public bool MergeEnabled { get; set; }
}
