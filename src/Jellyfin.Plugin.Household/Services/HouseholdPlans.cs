using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Session;
using MediaBrowser.Model.Session;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.Household.Services;

/// <summary>
/// The household admin's plan, shared with the household's created profiles (owner, Dec 1 2026):
/// - every 5 minutes (the cantv bridge's own cadence) the admin's plan fields are copied onto the created profiles, so a plan
///   that ends turns them to browse-only too;
/// - screens: when someone in the group starts playing and the group is over the admin's "at a time" limit, the stream that
///   just started is stopped with a message. Streams already playing are never touched.
/// </summary>
public sealed class HouseholdPlans : IHostedService, IDisposable
{
    private readonly HouseholdService _svc;
    private readonly ISessionManager _sessions;
    private readonly ILogger<HouseholdPlans> _log;
    private Timer? _timer;

    public HouseholdPlans(HouseholdService svc, ISessionManager sessions, ILogger<HouseholdPlans> log)
    {
        _svc = svc;
        _sessions = sessions;
        _log = log;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _sessions.PlaybackStart += OnPlaybackStart;
        _timer = new Timer(_ => Mirror(), null, TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(5));
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _sessions.PlaybackStart -= OnPlaybackStart;
        _timer?.Change(Timeout.Infinite, Timeout.Infinite);
        return Task.CompletedTask;
    }

    public void Dispose() => _timer?.Dispose();

    private void Mirror()
    {
        try
        {
            _svc.MirrorAll();
        }
        catch (Exception e)
        {
            _log.LogWarning("[household] plan mirror failed ({Type})", e.GetType().Name);
        }
    }

    private void OnPlaybackStart(object? sender, PlaybackProgressEventArgs e)
    {
        var session = e.Session;
        if (session is null || session.UserId == Guid.Empty)
        {
            return;
        }

        _ = Task.Run(async () =>
        {
            try
            {
                var g = _svc.PlanGroupOf(session.UserId);
                if (g is not { } grp || grp.Limit <= 0)
                {
                    return;
                }

                var playing = _sessions.Sessions.Where(s => s.NowPlayingItem is not null && grp.Group.Contains(s.UserId)).Select(s => s.Id).Distinct().Count();
                if (playing <= grp.Limit)
                {
                    return;
                }

                await _sessions.SendMessageCommand(null, session.Id, new MessageCommand
                {
                    Header = "Too many screens",
                    Text = "Your household is already watching on " + grp.Limit + (grp.Limit == 1 ? " screen" : " screens") + ".",
                    TimeoutMs = 8000,
                }, CancellationToken.None).ConfigureAwait(false);
                await _sessions.SendPlaystateCommand(null, session.Id, new PlaystateRequest { Command = PlaystateCommand.Stop }, CancellationToken.None).ConfigureAwait(false);
                _log.LogInformation("[household] stopped a stream over the household's screen limit");
            }
            catch (Exception ex)
            {
                _log.LogWarning("[household] screen check failed ({Type})", ex.GetType().Name);
            }
        });
    }
}
