using System;
using UnityEngine;

/// <summary>
/// Decides WHEN an interstitial may be shown. Knows nothing about the ad SDK — AdsService
/// asks this first and only then talks to LevelPlay, so the rules can be tuned (or tested)
/// without touching ad code.
///
/// Rules (approved plan F2, 2026-12-02):
///   - never during the player's first app session (let them like the game first);
///   - at most one interstitial every <see cref="MatchesBetweenAds"/> finished matches;
///   - and at least <see cref="MinMinutesBetweenAds"/> real minutes since the last one.
/// No round cap exists by design, so matches can be long — the time rule is the one that
/// usually bites for short sessions, the match rule for long ones.
///
/// State lives in PlayerPrefs (same approach as MatchStats) so caps survive app restarts:
/// closing and reopening the app must not "reset" the player into seeing an ad sooner.
/// </summary>
public static class AdFrequencyPolicy
{
    public const int MatchesBetweenAds    = 3;
    public const int MinMinutesBetweenAds = 4;

    private const string SessionCountKey        = "Ads_SessionCount";
    private const string MatchesSinceLastAdKey  = "Ads_MatchesSinceLastAd";
    // DateTime ticks don't fit in an int, so stored as string (PlayerPrefs has no long).
    private const string LastAdUtcTicksKey      = "Ads_LastAdUtcTicks";

    private static bool _sessionCounted;

    /// <summary>Call once per app launch (AdsService does it on startup). Idempotent per launch.</summary>
    public static void RecordSessionStart()
    {
        if (_sessionCounted) return;
        _sessionCounted = true;
        PlayerPrefs.SetInt(SessionCountKey, PlayerPrefs.GetInt(SessionCountKey, 0) + 1);
        PlayerPrefs.Save();
    }

    /// <summary>True during the player's first app launch, when ads never show.</summary>
    public static bool IsFirstSession => PlayerPrefs.GetInt(SessionCountKey, 0) <= 1;

    /// <summary>Call when a match ends (win screen shown), solo or online.</summary>
    public static void RecordMatchFinished()
    {
        PlayerPrefs.SetInt(MatchesSinceLastAdKey, PlayerPrefs.GetInt(MatchesSinceLastAdKey, 0) + 1);
        PlayerPrefs.Save();
    }

    /// <summary>Call only after an interstitial was actually displayed (not on load/show failure).</summary>
    public static void RecordInterstitialShown()
    {
        PlayerPrefs.SetInt(MatchesSinceLastAdKey, 0);
        PlayerPrefs.SetString(LastAdUtcTicksKey, DateTime.UtcNow.Ticks.ToString());
        PlayerPrefs.Save();
    }

    /// <summary>True when all frequency rules allow an interstitial right now.</summary>
    /// <param name="hasNoAds">Player bought "Quitar anuncios" — always wins over every rule.</param>
    /// <param name="skipFirstSessionRule">Web portal: most web players visit once, so waiting
    /// for a 2nd session there would mean almost no ads at all. Match/time caps still apply.</param>
    public static bool CanShowInterstitial(bool hasNoAds, bool skipFirstSessionRule = false)
    {
        if (hasNoAds) return false;
        if (IsFirstSession && !skipFirstSessionRule) return false;
        if (PlayerPrefs.GetInt(MatchesSinceLastAdKey, 0) < MatchesBetweenAds) return false;
        return MinutesSinceLastAd() >= MinMinutesBetweenAds;
    }

    private static double MinutesSinceLastAd()
    {
        // Missing or corrupt value = "never shown": allow, instead of blocking ads forever.
        if (!long.TryParse(PlayerPrefs.GetString(LastAdUtcTicksKey, ""), out long ticks))
            return double.MaxValue;

        // Device clock moved backwards → negative span. Treating it as "long ago" avoids
        // blocking ads for days after a clock change; the match rule still caps frequency.
        double minutes = (DateTime.UtcNow - new DateTime(ticks, DateTimeKind.Utc)).TotalMinutes;
        return minutes < 0 ? double.MaxValue : minutes;
    }
}
