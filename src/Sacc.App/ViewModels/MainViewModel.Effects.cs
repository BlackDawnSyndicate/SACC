using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using System.Windows.Threading;
using Sacc.App.Infrastructure;
using Sacc.Core;
using Sacc.Core.Intel;
using Sacc.Core.Model;

namespace Sacc.App.ViewModels;

/// <summary>
/// Phase D, slice D3 — Effects + BDA (battle-damage assessment). An admin command with a checkable outcome is
/// recorded as an <see cref="Effect"/>; SACC then confirms it landed by re-reading game state. Today the one
/// verifiable effect is a map teleport: after you teleport a player, the next <c>#ListPlayers</c> read that
/// arrives <em>after</em> the command is checked — is the player now at the mark? — closing the OODA loop
/// (observe → … → act → assess) rather than leaving "did it work?" to the eye. The assessment itself is the
/// pure <see cref="Bda"/> evaluator in Core; this class records effects and feeds it the live reads.
/// </summary>
public sealed partial class MainViewModel
{
    private const double TeleportToleranceCm = 1500;          // within ~15 m of the mark counts as landed
    private static readonly TimeSpan EffectTimeout = TimeSpan.FromMinutes(2);
    private const int MaxEffects = 25;

    private DispatcherTimer? _bdaTimer;
    private ICommand? _clearEffects;

    /// <summary>Recent issued effects, newest first, each carrying its live BDA verdict.</summary>
    public ObservableCollection<EffectVM> Effects { get; } = new();

    public bool HasEffects => Effects.Count > 0;
    public string EffectsLabel => $"Recent actions ({Effects.Count})";

    public ICommand ClearEffectsCommand => _clearEffects ??= new RelayCommand(() =>
    {
        Effects.Clear();
        Raise(nameof(HasEffects));
        Raise(nameof(EffectsLabel));
        StopBdaTimerIfIdle();
    }, () => Effects.Count > 0);

    /// <summary>Record a teleport we just sent, so BDA can confirm the player actually arrived on the next read.</summary>
    private void RecordTeleportEffect(PlayerRecord player, Vec3 dest)
    {
        var name = string.IsNullOrWhiteSpace(player.Nickname) ? player.SteamId : player.Nickname;
        var fx = new Effect(Effect.NewId(), EffectKind.TeleportPlayer, player.SteamId, name,
            DateTime.Now, dest, TeleportToleranceCm, EffectTimeout);

        Effects.Insert(0, new EffectVM(fx));
        while (Effects.Count > MaxEffects) Effects.RemoveAt(Effects.Count - 1);
        Raise(nameof(HasEffects));
        Raise(nameof(EffectsLabel));

        EvaluateEffects();   // almost certainly Pending until a post-teleport read lands
        StartBdaTimer();
    }

    /// <summary>
    /// Assess every still-pending effect against the latest known player positions. Called on each player
    /// refresh (a fresh read can confirm) and on a slow timer (so an effect times out even if you never re-read).
    /// </summary>
    private void EvaluateEffects()
    {
        if (Effects.Count == 0) return;

        var now = DateTime.Now;
        var snapshot = new Dictionary<string, (Vec3 Pos, DateTime Seen)>(StringComparer.Ordinal);
        foreach (var p in Players)
            if (p.Location is { } loc && p.SteamId.Length > 0)
                snapshot[p.SteamId] = (loc, p.LastSeen);

        foreach (var vm in Effects)
        {
            if (vm.Verdict != BdaVerdict.Pending) continue;   // a reached verdict is final
            var r = Bda.Evaluate(vm.Model, snapshot, now);
            vm.Verdict = r.Verdict;
            vm.Detail = r.Message;
        }
        StopBdaTimerIfIdle();
    }

    private void StartBdaTimer()
    {
        if (_bdaTimer == null)
        {
            _bdaTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
            _bdaTimer.Tick += (_, _) => EvaluateEffects();
        }
        if (!_bdaTimer.IsEnabled && Effects.Any(e => e.Verdict == BdaVerdict.Pending)) _bdaTimer.Start();
    }

    private void StopBdaTimerIfIdle()
    {
        if (_bdaTimer is { IsEnabled: true } && !Effects.Any(e => e.Verdict == BdaVerdict.Pending)) _bdaTimer.Stop();
    }
}

/// <summary>View-model for one issued effect: the immutable <see cref="Effect"/> plus its live BDA verdict.</summary>
public sealed class EffectVM : ObservableObject
{
    public EffectVM(Effect model) => Model = model;

    public Effect Model { get; }

    private BdaVerdict _verdict = BdaVerdict.Pending;
    private string _detail = "Waiting for the next player read…";

    public BdaVerdict Verdict
    {
        get => _verdict;
        set { if (Set(ref _verdict, value)) { Raise(nameof(VerdictText)); Raise(nameof(IsPending)); } }
    }

    public string Detail { get => _detail; set => Set(ref _detail, value); }

    public bool IsPending => _verdict == BdaVerdict.Pending;

    public string Title => Model.Kind == EffectKind.TeleportPlayer ? $"Teleport {Model.TargetName}" : Model.TargetName;

    public string IssuedText => Model.Issued.ToString("HH:mm:ss");

    public string VerdictText => _verdict switch
    {
        BdaVerdict.Confirmed => "✓ confirmed",
        BdaVerdict.Failed => "✗ not where expected",
        BdaVerdict.Expired => "— unconfirmed",
        _ => "… checking",
    };
}
