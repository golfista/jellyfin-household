using System.Security.Claims;
using System.Text.Json;
using Jellyfin.Database.Implementations.Entities;
using Jellyfin.Plugin.Household.Services;
using MediaBrowser.Common.Api;
using MediaBrowser.Controller.Library;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Jellyfin.Plugin.Household.Api;

/// <summary>Shared bits: camelCase JSON, the {error, message} shape, who's calling.</summary>
public abstract class HouseholdControllerBase : ControllerBase
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true };

    protected HouseholdControllerBase(IUserManager users) => Users = users;

    protected IUserManager Users { get; }

    protected ActionResult Json(object? value, int status = 200) => new JsonResult(value, JsonOptions) { StatusCode = status };

    protected User? Caller()
    {
        var raw = User.Claims.FirstOrDefault(c => c.Type.Equals("Jellyfin-UserId", StringComparison.OrdinalIgnoreCase))?.Value;
        return Guid.TryParse(raw, out var id) && id != Guid.Empty ? Users.GetUserById(id) : null;
    }

    protected string? Claim(string type) => User.Claims.FirstOrDefault(c => c.Type.Equals(type, StringComparison.OrdinalIgnoreCase))?.Value;

    protected async Task<ActionResult> RunAsync(Func<User, Task<object?>> action)
    {
        var me = Caller();
        if (me is null)
        {
            return Json(new { error = "unauthorized", message = "sign in as a user" }, 401);
        }

        try
        {
            var result = await action(me).ConfigureAwait(false);
            return result is null ? NoContent() : Json(result);
        }
        catch (ApiException e)
        {
            var body = new Dictionary<string, object?> { ["error"] = e.Code, ["message"] = e.Message };
            if (e.Extra is not null)
            {
                foreach (var p in e.Extra.GetType().GetProperties())
                {
                    body[p.Name] = p.GetValue(e.Extra);
                }
            }

            return Json(body, e.Status);
        }
    }

    protected Task<ActionResult> Run(Func<User, object?> action) => RunAsync(u => Task.FromResult(action(u)));
}

/// <summary>Members' routes (feature `household`): the picker, switching, PINs, invites (kids' approvals were removed in 0.9.0).</summary>
[ApiController]
[Route("household")]
public sealed class HouseholdController : HouseholdControllerBase
{
    private readonly HouseholdService _svc;
    private readonly AvatarLibrary _avatars;

    public HouseholdController(HouseholdService svc, AvatarLibrary avatars, IUserManager users)
        : base(users)
    {
        _svc = svc;
        _avatars = avatars;
    }

    public sealed class HouseholdBody
    {
        public string? Pin { get; set; }

        public string? CurrentPin { get; set; }

        public string? UserId { get; set; }

        public string? UserName { get; set; }

        public string? HouseholdName { get; set; }

        public string? Token { get; set; }

        public string? Code { get; set; }

        public bool? Accept { get; set; }

        public bool? Approve { get; set; }
    }

    /// <summary>Lets the apps probe for the plugin (no sign-in needed).</summary>
    [HttpGet("features")]
    [AllowAnonymous]
    public ActionResult Features() => Json(new { features = new[] { "household", "createProfiles", "order", "profileImage", "rating", "avatarPresets", "pinOnlySwitch" }.Concat(Plugin.Instance?.Configuration.MergeEnabled == true ? new[] { "merge" } : []).ToArray(), version = Plugin.Instance?.Version.ToString(), rememberHours = Math.Clamp(Plugin.Instance?.Configuration.WebRememberHours ?? 24, 0, 24 * 30), open = Plugin.Instance?.Configuration.OpenToEveryone ?? false });

    /// <summary>The website script (injected into index.html at startup; the URL carries the plugin version).</summary>
    [HttpGet("web/household.js")]
    [AllowAnonymous]
    public ActionResult Script()
    {
        var s = typeof(Plugin).Assembly.GetManifestResourceStream("Jellyfin.Plugin.Household.Web.household.js");
        if (s is null)
        {
            return NotFound();
        }

        Response.Headers.CacheControl = "public, max-age=604800, immutable";
        return File(s, "application/javascript; charset=utf-8");
    }

    /// <summary>Preset pictures, one row per collection (0.7.9): {id, name, defaults, builtin, images:[{id, url}]}. PUT a profile's image with {preset: id}.</summary>
    [HttpGet("avatars")]
    public Task<ActionResult> Avatars() => Run(_ => _avatars.List());

    /// <summary>A preset picture file (no sign-in: server art, like Jellyfin's own user images). Only files the library lists.</summary>
    [HttpGet("avatars/{collection}/{file}")]
    [AllowAnonymous]
    public ActionResult AvatarFile([FromRoute] string collection, [FromRoute] string file)
    {
        if (_avatars.Find(collection, file) is not { } f)
        {
            return NotFound();
        }

        Response.Headers.CacheControl = "public, max-age=2592000";   // URLs carry ?v=<mtime>
        return PhysicalFile(f.Path, f.Mime);
    }

    // ---- merging households (0.8.0)
    [HttpPost("merge/code")]
    public Task<ActionResult> MergeCode() => Run(u => _svc.MergeCode(u));

    [HttpPost("merge/preview")]
    public Task<ActionResult> MergePreview([FromBody] HouseholdService.HouseholdMergeBody body) => Run(u => _svc.MergePreview(u, body.Code));

    [HttpPost("merge")]
    public Task<ActionResult> Merge([FromBody] HouseholdService.HouseholdMergeBody body) => Run(u => _svc.MergeAccept(u, body.Code));

    [HttpGet("me")]
    [Authorize]
    public Task<ActionResult> Me() => Run(u => _svc.Me(u));

    [HttpPost("switch")]
    [Authorize]
    public Task<ActionResult> Switch([FromBody] HouseholdService.HouseholdSwitchRequest body)
        => RunAsync(async u => (object?)await _svc.Switch(u, body, Claim("Jellyfin-Client"), Claim("Jellyfin-Version"), HttpContext.Connection.RemoteIpAddress?.ToString(), Claim("Jellyfin-DeviceId")).ConfigureAwait(false));

    [HttpPut("me/pin")]
    [Authorize]
    public Task<ActionResult> SetPin([FromBody] HouseholdBody body) => Run(u => { _svc.SetPin(u, body.Pin, body.CurrentPin, Claim("Jellyfin-DeviceId")); return null; });

    [HttpDelete("me/pin")]
    [Authorize]
    public Task<ActionResult> ClearPin([FromBody] HouseholdBody? body) => Run(u => { _svc.ClearPin(u, body?.CurrentPin, Claim("Jellyfin-DeviceId")); return null; });

    /// <summary>Start a household (the picker's "+"), with yourself as household admin.</summary>
    [HttpPost("")]
    [Authorize]
    public Task<ActionResult> Create([FromBody] HouseholdBody? body) => Run(u => _svc.Create(u, body?.HouseholdName));

    /// <summary>A one-time invite link token (7 days): {token, expiresAt}. Put it in the link's #fragment, never a query string.</summary>
    [HttpPost("invites/link")]
    [Authorize]
    public Task<ActionResult> InviteLink() => Run(u => _svc.InviteLink(u));

    /// <summary>A one-time 6-character join code (24 h): {code, expiresAt}.</summary>
    [HttpPost("invites/code")]
    [Authorize]
    public Task<ActionResult> InviteCode() => Run(u => _svc.InviteCode(u));

    /// <summary>Join with {token} (link) or {code}.</summary>
    [HttpPost("join")]
    [Authorize]
    public Task<ActionResult> Join([FromBody] HouseholdBody body) => Run(u => _svc.Join(u, body.Token, body.Code));

    [HttpPost("me/pin/seen")]
    [Authorize]
    public Task<ActionResult> PinSeen() => Run(u => { _svc.PinResetSeen(u); return null; });

    [HttpDelete("me/membership")]
    [Authorize]
    public Task<ActionResult> Leave() => Run(u => { _svc.Leave(u); return null; });

    [HttpPost("invites")]
    [Authorize]
    public Task<ActionResult> Invite([FromBody] HouseholdBody body) => Run(u => _svc.InviteUser(u, body.UserName, body.HouseholdName));

    [HttpPut("invites/{id:long}")]
    [Authorize]
    public Task<ActionResult> AnswerInvite([FromRoute] long id, [FromBody] HouseholdBody body) => Run(u => { _svc.AnswerInvite(u, id, body.Accept == true); return null; });

    [HttpDelete("members/{userId}")]
    [Authorize]
    public Task<ActionResult> Remove([FromRoute] string userId) => Run(u => { _svc.RemoveByOwner(u, userId); return null; });

    [HttpDelete("{id:long}")]
    [Authorize]
    public Task<ActionResult> Delete([FromRoute] long id) => Run(u => { _svc.Delete(u, id); return null; });

    // ---- created profiles (0.6.0): no sign-in of their own until claimed

    public sealed class HouseholdNewProfile
    {
        public string? Name { get; set; }
    }

    /// <summary>POST household/profiles {name} → {userId, name}. 409 household_full {maxProfiles}.</summary>
    [HttpPost("profiles")]
    [Authorize]
    public Task<ActionResult> CreateProfile([FromBody] HouseholdNewProfile body) => Run(u => _svc.CreateProfile(u, body.Name));

    /// <summary>POST household/profiles/{userId}/claim {username, password, pin?, deviceKey?, approvalPin?}: give it its own sign-in.</summary>
    [HttpPost("profiles/{userId}/claim")]
    [Authorize]
    public Task<ActionResult> Claim([FromRoute] string userId, [FromBody] HouseholdService.HouseholdClaimBody body)
        => RunAsync(async u => { await _svc.ClaimProfile(u, userId, body, Claim("Jellyfin-DeviceId")).ConfigureAwait(false); return null; });

    /// <summary>DELETE household/profiles/{userId} {pin?, deviceKey?, approvalPin?}: deletes an unclaimed created profile and its history.</summary>
    [HttpDelete("profiles/{userId}")]
    [Authorize]
    public Task<ActionResult> DeleteProfile([FromRoute] string userId, [FromBody] HouseholdService.HouseholdProfileEdit? body)
        => Run(u => { _svc.DeleteProfile(u, userId, body ?? new HouseholdService.HouseholdProfileEdit(), Claim("Jellyfin-DeviceId")); return null; });

    // ---- the Edit section (0.7.0): order (household admin), pictures (like renaming), age ratings (adults, on created or limited profiles)

    /// <summary>PUT household/order {userIds}: every member, in picker order. Household admin only; 422 bad_order.</summary>
    [HttpPut("order")]
    [Authorize]
    public Task<ActionResult> SetOrder([FromBody] HouseholdService.HouseholdOrderBody body) => Run(u => { _svc.SetOrder(u, body.UserIds); return null; });

    /// <summary>PUT household/profiles/{userId}/image {data (base64 JPEG/PNG/WebP, max 2 MB), pin?, deviceKey?, approvalPin?}.</summary>
    [HttpPut("profiles/{userId}/image")]
    [Authorize]
    public Task<ActionResult> SetImage([FromRoute] string userId, [FromBody] HouseholdService.HouseholdImageBody body)
        => RunAsync(async u => { await _svc.SetImage(u, userId, body, Claim("Jellyfin-DeviceId")).ConfigureAwait(false); return null; });

    [HttpDelete("profiles/{userId}/image")]
    [Authorize]
    public Task<ActionResult> ClearImage([FromRoute] string userId, [FromBody] HouseholdService.HouseholdImageBody? body)
        => RunAsync(async u => { await _svc.ClearImage(u, userId, body ?? new HouseholdService.HouseholdImageBody(), Claim("Jellyfin-DeviceId")).ConfigureAwait(false); return null; });

    /// <summary>GET household/ratings: [{name, score, subScore}] lowest first.</summary>
    [HttpGet("ratings")]
    [Authorize]
    public Task<ActionResult> Ratings() => Run(_ => _svc.Ratings());

    /// <summary>PUT household/profiles/{userId}/rating {score|null, subScore}: 403 not_allowed, 422 bad_rating.</summary>
    [HttpPut("profiles/{userId}/rating")]
    [Authorize]
    public Task<ActionResult> SetRating([FromRoute] string userId, [FromBody] HouseholdService.HouseholdRatingBody body)
        => RunAsync(async u => { await _svc.SetRating(u, userId, body).ConfigureAwait(false); return null; });

    // ---- editing profiles: any member, unless the profile has a PIN (then its PIN or this device's key)

    [HttpPut("profiles/{userId}")]
    [Authorize]
    public Task<ActionResult> Rename([FromRoute] string userId, [FromBody] HouseholdService.HouseholdProfileEdit body)
        => RunAsync(async u => { await _svc.RenameProfile(u, userId, body).ConfigureAwait(false); return null; });

    [HttpPut("profiles/{userId}/pin")]
    [Authorize]
    public Task<ActionResult> SetProfilePin([FromRoute] string userId, [FromBody] HouseholdService.HouseholdProfileEdit body) => Run(u => { _svc.SetProfilePin(u, userId, body, Claim("Jellyfin-DeviceId")); return null; });

    [HttpDelete("profiles/{userId}/pin")]
    [Authorize]
    public Task<ActionResult> ClearProfilePin([FromRoute] string userId, [FromBody] HouseholdService.HouseholdProfileEdit body) => Run(u => { _svc.ClearProfilePin(u, userId, body, Claim("Jellyfin-DeviceId")); return null; });

    /// <summary>"Skip PIN on this device": needs the profile's PIN; returns {deviceKey} for this device only.</summary>
    [HttpPost("profiles/{userId}/devices")]
    [Authorize]
    public Task<ActionResult> RememberDevice([FromRoute] string userId, [FromBody] HouseholdService.HouseholdProfileEdit body) => Run(u => _svc.RememberDevice(u, userId, body));

    /// <summary>Devices that skip the PIN (POST with the PIN/device key in the body, so it never goes in a URL).</summary>
    [HttpPost("profiles/{userId}/devices/list")]
    [Authorize]
    public Task<ActionResult> Devices([FromRoute] string userId, [FromBody] HouseholdService.HouseholdProfileEdit body) => Run(u => _svc.Devices(u, userId, body));

    [HttpDelete("profiles/{userId}/devices/{id:long}")]
    [Authorize]
    public Task<ActionResult> ForgetDevice([FromRoute] string userId, [FromRoute] long id, [FromBody] HouseholdService.HouseholdProfileEdit body) => Run(u => { _svc.ForgetDevice(u, userId, id, body); return null; });

}

/// <summary>Server admins (dashboard → Household).</summary>
[ApiController]
[Route("household/admin")]
[Authorize(Policy = Policies.RequiresElevation)]
public sealed class HouseholdAdminController : HouseholdControllerBase
{
    private readonly HouseholdService _svc;
    private readonly AvatarLibrary _avatars;

    public HouseholdAdminController(HouseholdService svc, AvatarLibrary avatars, IUserManager users)
        : base(users)
    {
        _svc = svc;
        _avatars = avatars;
    }

    public sealed class HouseholdAvatarAdminBody
    {
        public string? Name { get; set; }

        public bool? Defaults { get; set; }

        /// <summary>-1 = one place earlier, 1 = one place later.</summary>
        public int? Move { get; set; }

        /// <summary>A picture as base64 (JPEG, PNG or WebP, at most 2 MB).</summary>
        public string? Data { get; set; }
    }

    // ---- preset pictures (0.7.9, owner Dec 2 2026): folders on the server + settings for each
    [HttpGet("avatars")]
    public Task<ActionResult> Avatars() => Run(_ => new { root = _avatars.Root, collections = _avatars.List(true) });

    [HttpPost("avatars")]
    public Task<ActionResult> NewCollection([FromBody] HouseholdAvatarAdminBody body) => Run(_ => _avatars.Create(body.Name));

    [HttpPut("avatars/{id}")]
    public Task<ActionResult> EditCollection([FromRoute] string id, [FromBody] HouseholdAvatarAdminBody body) => Run(_ => { _avatars.Update(id, body.Name, body.Defaults, body.Move); return null; });

    [HttpDelete("avatars/{id}")]
    public Task<ActionResult> DeleteCollection([FromRoute] string id) => Run(_ => { _avatars.Delete(id); return null; });

    [HttpPost("avatars/{id}/images")]
    [RequestSizeLimit(4 * 1024 * 1024)]
    public Task<ActionResult> AddPicture([FromRoute] string id, [FromBody] HouseholdAvatarAdminBody body) => Run(_ => _avatars.AddImage(id, body.Data));

    [HttpDelete("avatars/{id}/images/{file}")]
    public Task<ActionResult> RemovePicture([FromRoute] string id, [FromRoute] string file) => Run(_ => { _avatars.RemoveImage(id, file); return null; });

    public sealed class HouseholdAdminBody
    {
        public string? Name { get; set; }

        public string? OwnerUserId { get; set; }

        public string? UserId { get; set; }
    }

    [HttpGet("households")]
    public Task<ActionResult> List() => Run(_ => _svc.AdminList());

    [HttpGet("users")]
    public Task<ActionResult> AllUsers() => Run(_ => Users.GetUsers().OrderBy(u => u.Username, StringComparer.OrdinalIgnoreCase).Select(u => new { userId = u.Id.ToString("N"), name = u.Username }).ToList());

    [HttpPost("households")]
    public Task<ActionResult> Create([FromBody] HouseholdAdminBody body) => Run(u => _svc.AdminCreate(u, body.Name, body.OwnerUserId));

    [HttpPut("households/{id:long}")]
    public Task<ActionResult> Rename([FromRoute] long id, [FromBody] HouseholdAdminBody body) => Run(u => { _svc.AdminRename(u, id, body.Name); return null; });

    [HttpDelete("households/{id:long}")]
    public Task<ActionResult> Delete([FromRoute] long id) => Run(u => { _svc.Delete(u, id); return null; });

    [HttpPost("households/{id:long}/members")]
    public Task<ActionResult> Add([FromRoute] long id, [FromBody] HouseholdAdminBody body) => Run(u => { _svc.AdminAdd(u, id, body.UserId); return null; });

    [HttpDelete("households/{id:long}/members/{userId}")]
    public Task<ActionResult> Remove([FromRoute] long id, [FromRoute] string userId) => Run(u => { _svc.AdminRemove(u, id, userId); return null; });

    [HttpPost("households/{id:long}/merge")]
    public Task<ActionResult> MergeInto([FromRoute] long id, [FromBody] HouseholdService.HouseholdMergeBody body) => Run(u => { _svc.AdminMerge(u, id, body.IntoId); return null; });

    [HttpDelete("pins/{userId}")]
    public Task<ActionResult> ResetPin([FromRoute] string userId) => Run(u => { _svc.AdminResetPin(u, userId); return null; });

    [HttpGet("log")]
    public Task<ActionResult> Log([FromQuery] int limit = 200) => Run(_ => _svc.AdminLog(limit));
}
