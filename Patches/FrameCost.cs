using System;
using System.Diagnostics;
using System.Text;

namespace HumankindAssetFramework
{
    // PER-FRAME COST METER (2026-08-21). "Should be under 1%" is an estimate; this is the number. Every HAF entry point
    // that runs per frame — the Plugin.Update fan-out, bucket by bucket, and the per-pawn pose hook — is timed with
    // Stopwatch ticks and averaged over a 5-second window. The latest window is shown in the F8 panel and logged once
    // a minute, so a cost regression (or an improvement) is a line in the log, not a feeling. Main-thread only
    // (Update + the pose hook both run there); the counters are plain longs on purpose — no locks on the hot path.
    // The cost of the meter itself: two Stopwatch.GetTimestamp calls per bucket per frame (~25 ns each).
    // First run (2026-08-21): 5.6 ms/frame = 16.7% of a 30 fps frame — 15x the estimate. The buckets named it.
    internal static class FrameCost
    {
        // Buckets — one per Update call group + the pose hook (split: vanilla pawns' early-out vs OUR pawns' full path).
        public const int UpdateTotal = 0, PoseHook = 1, TickTexture = 2, RespawnPostLoad = 3, FireQueues = 4, DeployState = 5,
                         AnimStates = 6, EngineAudio = 7, SubPawnVisuals = 8, BattleCries = 9, Dials = 10, ClassScan = 11,
                         DistrictMeshSwap = 12, DistrictPolls = 13, BattleTurn = 14, FacingPersist = 15, PropRegister = 16,
                         Formation = 17, Rearm = 18, PoseOurs = 19, SelectorTile = 20, MainRows = 21, WonderRows = 22, HexDial = 23,
                         SelTileCfg = 24, SelTileLoop = 25, SelTileBind = 26, SelTileAlbedo = 27, SelTileFlat = 28,   // SelectorTile sub-buckets
                         PoseSweep = 29, PoseAdjust = 30, PoseAnim = 31, PoseAim = 32, PoseDonor = 33,   // PoseOurs sub-buckets (nested inside PoseOurs); PoseDonor = the donor-clip branch (helicopters) (nested inside SelectorTile, so they double-count in a sum — read them as a breakdown)
                         // SelTileLoop split (2026-08-23): SelectorTile is 219 µs — 36% of HAF's whole per-frame cost —
                         // and `SelTileLoop ≈ SelectorTile` in every reading, so it is the loop, not the bind. The loop
                         // walks EVERY district the game presents to find the one or two that are ours, so the question
                         // that decides where to look is whether the cost is the SCAN (many districts skipped cheaply,
                         // ×N per frame) or the WORK (few districts, expensive each). These two answer it, and their
                         // CALL counts are the district counts — the thing nothing currently reports.
                         SelTileSkip = 34, SelTileOurs = 35,
                         // Formation split (2026-08-23): `Formation` entered the top six at 61.8 µs in a battle scene
                         // and accounted for essentially the whole rise in `Update` (166 → 224 µs) — outside the ~13%
                         // noise band §2 measures for that bucket, so it is signal. The poll does two unrelated
                         // things: a `pending` RETRY (already throttled to 1-in-60 frames) and `MaybeReinstantiate`,
                         // a 1-in-5-frame scan over EVERY army that does an uncached `AccessTools.Field` +
                         // `GetProperty` PER ARMY — the same shape as the WonderRows find (uncached lookup on a
                         // timer, 1,350 µs) and the SelectorTile scan.
                         // Which it is decides where to look, exactly as SelTileSkip/SelTileOurs did, so measure
                         // before touching: FormRetry vs FormScan, and inside the scan the per-army loop split into
                         // armies SKIPPED (cheap × many) vs armies MATCHED (expensive × few). Their CALL counts are
                         // the army counts — the number nothing currently reports.
                         FormRetry = 36, FormScan = 37, FormScanSkip = 38, FormScanOurs = 39,
                         // PoseDonor split (2026-08-23). Measured, not suspected: in one session `pose ours` ran
                         // 5,678 ns/add with PoseDonor absent from the top six, and 20,589 / 22,406 ns/add with
                         // PoseDonor at 72-74% of it — a 4x swing on the same pawn count, far outside the ~11% the
                         // noise floor allows. So the donor-clip branch IS the variable cost of the pose hook.
                         // That branch is one bucket wrapping NINE applies (DumpDonorChannels latches after the
                         // first call per model, so it is not the cost). Grouped by the KIND of work each does,
                         // because that is what decides the fix:
                         //   DonorRig    bone/channel writes      ApplyRotorSpin, ApplyRotorTrim
                         //   DonorWorld  world queries + raycasts ApplyPositionOffset, ApplyCombatZ, ApplyTerrainHug
                         //   DonorMotion arithmetic on the entry  ApplyTurnEase, ApplyMoveTilt, ApplyGunElevation, ApplyScale
                         // DonorWorld is where §2's already-fixed "two raycasts per helicopter per frame" lived, so
                         // it is the one to disprove first rather than assume.
                         DonorRig = 40, DonorWorld = 41, DonorMotion = 42,
                         // HugScan (2026-08-23): the district rescan inside ApplyTerrainHug is a
                         // FindObjectsOfType scene walk — ~50-75 ms — throttled to at most 1-in-3s. Measured as
                         // 492 µs of DonorWorld's 496 µs, i.e. 99% of the donor branch, which made a ONE-OFF STALL
                         // look like a per-frame cost: a 5 s window at 30 fps spreads a single 74 ms scan across
                         // 150 frames as ~490 µs/frame. §1 says the meter is a budget tool, not a hitch detector,
                         // and this is that sentence happening. Its own bucket so the stall is attributed to the
                         // scan instead of to the helicopter whose frame happened to trigger it — the per-pawn
                         // donor cost is then readable as the ~4 µs it actually is.
                         HugScan = 43,
                         // DumpNearbyPawns — the hideSubPawns ghost census on its own 10 s timer. It shared PoseSweep's bucket
                         // AND the sweep's Begin/End sat at the call site, so `cl[PoseSweep]` counted pawn adds, not sweeps
                         // (review of PR #49, 2026-09-14). Each is now timed INSIDE its throttle, in its own bucket.
                         PoseNear = 44,
                         // The yield icon restyle's poll (2026-12-09): a bool test while it is off, a walk over the
                         // feedback layer's materials every 15th frame while it is on (YieldIconStyle.Tick).
                         YieldIcons = 45,
                         // The nation flag's per-pawn switch (2026-12-16), nested inside PoseOurs: a bool test for a
                         // model without a flag piece; for one with it, the owner lookup and one raw comparison of
                         // the base descriptor per frame.
                         NationFlag = 46,
                         CameraPersist = 47,   // the map view kept for the next save: a few member reads every 15th frame
                         // Free map rotation (2026-12-28, CameraFreeRotate.Tick): a bool test while it is off; while it
                         // is on, a key test per frame and a few member reads every 15th frame.
                         CameraFreeRotate = 48,
                         // The yield icons turned with the map (2026-12-29, CameraIconTurn.Tick): until the map is first
                         // turned in a session, one read of the map camera's heading a frame and a member read every
                         // 15th; from then on the layers' render outputs and command buffers every frame.
                         CameraIconTurn = 49,
                         // Its render-loop hooks, from a session's first turn on (before it they return on one bool
                         // test and are not counted): the search of every fetched pass for the icon layers' command
                         // buffers, the materials read and the five values written when it is found, and the matrix
                         // worked out again for the game's plain bind. Several calls a frame, not inside Update(total).
                         CameraIconPass = 50;
        [ProcessLived("literal bucket label table")] static readonly string[] names =
        {
            "Update(total)", "PoseVanilla", "TickTexture", "RespawnPostLoad", "FireQueues", "DeployState", "AnimStates", "EngineAudio",
            "SubPawnVisuals", "BattleCries", "Dials", "ClassScan", "DistrictMeshSwap", "DistrictDbg", "BattleTurn", "FacingPersist",
            "PropRegister", "Formation", "Rearm", "PoseOurs", "SelectorTile", "MainRows", "WonderRows", "HexDial",
            "SelTileCfg", "SelTileLoop", "SelTileBind", "SelTileAlbedo", "SelTileFlat", "PoseSweep", "PoseAdjust", "PoseAnim", "PoseAim", "PoseDonor",
            "SelTileSkip", "SelTileOurs",
            "FormRetry", "FormScan", "FormScanSkip", "FormScanOurs",
            "DonorRig", "DonorWorld", "DonorMotion",
            "HugScan",
            "PoseNear",
            "YieldIcons",
            "NationFlag",
            "CameraPersist",
            "CameraFreeRotate",
            "CameraIconTurn",
            "CameraIconPass",
        };
        public static int Count => names.Length;
        public static string Name(int bucket) => names[bucket];

        [ProcessLived("per-MEASUREMENT-WINDOW counters, reset by EndFrame every 5s - not session state")] static readonly long[] ticks = new long[names.Length];
        [ProcessLived("per-measurement-window counters, reset by EndFrame - not session state")] static readonly long[] calls = new long[names.Length];
        static int frames;
        static long windowStart;
        static float nextLogAt;
        public const float WindowSeconds = 5f;

        // The latest completed window, formatted. Empty until the first window closes.
        public static string Summary { get; private set; } = "";
        public static string Detail  { get; private set; } = "";

        public static long Begin() => Stopwatch.GetTimestamp();
        public static void End(int bucket, long t0) { ticks[bucket] += Stopwatch.GetTimestamp() - t0; calls[bucket]++; }

        // Called once per Update after all buckets; closes the window every WindowSeconds.
        public static void EndFrame(float realtime)
        {
            frames++;
            if (windowStart == 0) { windowStart = Stopwatch.GetTimestamp(); return; }
            double elapsed = (Stopwatch.GetTimestamp() - windowStart) / (double)Stopwatch.Frequency;
            if (elapsed < WindowSeconds) return;
            var snap = Format(ticks, calls, frames, elapsed, Stopwatch.Frequency, out string detail);
            Summary = snap; Detail = detail;
            if (realtime >= nextLogAt) { nextLogAt = realtime + 60f; Plugin.Log.LogInfo("[FrameCost] " + snap + " | " + detail); }
            Array.Clear(ticks, 0, ticks.Length); Array.Clear(calls, 0, calls.Length); frames = 0;
            windowStart = Stopwatch.GetTimestamp();
        }

        // PURE: turns one window's counters into the two report lines. Unit-tested.
        //   summary: "HAF 142 µs/frame (0.9% @ 60 fps) | Update 64 µs | pose vanilla 38 µs = 312 adds × 122 ns | pose ours 40 µs = 8 adds × 5000 ns"
        //   detail : "TickTexture 61 µs, PoseOurs 40 µs, ..." (top 6 buckets by cost, µs per frame, Update(total) excluded)
        internal static string Format(long[] tk, long[] cl, int frameCount, double elapsedSeconds, long frequency, out string detail)
        {
            if (frameCount <= 0) { detail = ""; return "no frames"; }
            double usPerTick = 1e6 / frequency;
            double fps = frameCount / Math.Max(elapsedSeconds, 1e-6);
            double frameUs = 1e6 / Math.Max(fps, 1e-6);
            double updateUs = tk[UpdateTotal] * usPerTick / frameCount;
            double poseVanUs = tk[PoseHook] * usPerTick / frameCount;
            double poseOurUs = tk[PoseOurs] * usPerTick / frameCount;
            // The icon turn's render-loop hooks run outside Update, like the pose hooks: counted into the total, and
            // stated below when they ran (a session whose map was turned).
            double iconPassUs = tk[CameraIconPass] * usPerTick / frameCount;
            double totalUs = updateUs + poseVanUs + poseOurUs + iconPassUs;
            double vanAdds = cl[PoseHook] / (double)frameCount, ourAdds = cl[PoseOurs] / (double)frameCount;
            double vanNs = cl[PoseHook] > 0 ? tk[PoseHook] * usPerTick * 1000.0 / cl[PoseHook] : 0;
            // The per-add mean for OUR pawns excludes the stray sweep (2026-09-14): PoseSweep is nested inside PoseOurs
            // and runs on a 2 s timer, so a sweep landing on one add inflated that window's "ns/add" without ever
            // showing as its own line. It is stated separately below when it ran, with its count.
            double sweepTicks = Math.Min(tk[PoseSweep], tk[PoseOurs]);
            double ourNs = cl[PoseOurs] > 0 ? (tk[PoseOurs] - sweepTicks) * usPerTick * 1000.0 / cl[PoseOurs] : 0;
            var summary = Inv($"HAF {totalUs:0} µs/frame ({100.0 * totalUs / frameUs:0.0}% @ {fps:0} fps) | Update {updateUs:0} µs | pose vanilla {poseVanUs:0} µs = {vanAdds:0} adds × {vanNs:0} ns | pose ours {poseOurUs:0} µs = {ourAdds:0} adds × {ourNs:0} ns");
            if (cl[CameraIconPass] > 0)
                summary += Inv($" | icon turn hooks {iconPassUs:0.#} µs = {cl[CameraIconPass] / (double)frameCount:0} calls × {tk[CameraIconPass] * usPerTick * 1000.0 / cl[CameraIconPass]:0} ns");
            if (cl[PoseSweep] > 0)
            {
                double swUs = tk[PoseSweep] * usPerTick / frameCount;
                double swNs = tk[PoseSweep] * usPerTick * 1000.0 / cl[PoseSweep];
                summary += Inv($" | sweep {cl[PoseSweep] / (double)frameCount:0.##} runs/frame {swUs:0.#} µs ({swNs:0} ns ea)");
            }
            // DISTRICT SCAN, stated like the pose hook is (2026-08-23). SelectorTile is the biggest single bucket and
            // its cost divides two ways that need completely different fixes: too MANY districts walked per frame, or
            // too much work on the few that match. Printing both counts and the per-district cost makes that readable
            // at a glance instead of inferable from a total. Silent when the district axis isn't running.
            if (cl[SelTileSkip] + cl[SelTileOurs] > 0)
            {
                double skipUs = tk[SelTileSkip] * usPerTick / frameCount, oursUs = tk[SelTileOurs] * usPerTick / frameCount;
                double skipN = cl[SelTileSkip] / (double)frameCount, oursN = cl[SelTileOurs] / (double)frameCount;
                double skipNs = cl[SelTileSkip] > 0 ? tk[SelTileSkip] * usPerTick * 1000.0 / cl[SelTileSkip] : 0;
                double oursNs = cl[SelTileOurs] > 0 ? tk[SelTileOurs] * usPerTick * 1000.0 / cl[SelTileOurs] : 0;
                summary += Inv($" | districts {skipN:0} skipped {skipUs:0.#} µs ({skipNs:0} ns ea), {oursN:0} ours {oursUs:0.#} µs ({oursNs:0} ns ea)");
            }
            // DONOR-CLIP POSE, stated with its COUNT (2026-08-23). PoseDonor is 72-74% of PoseOurs when it runs, and
            // the total alone cannot distinguish a few helicopters costing a fortune each from every pawn costing a
            // little — which is the same question SelTileSkip/SelTileOurs was built to answer, and the answer decides
            // whether to attack per-call work or the number of calls. Silent when no donor-clip unit is live.
            if (cl[PoseDonor] > 0)
            {
                double dUs = tk[PoseDonor] * usPerTick / frameCount;
                double dN = cl[PoseDonor] / (double)frameCount;
                double dNs = tk[PoseDonor] * usPerTick * 1000.0 / cl[PoseDonor];
                double rigUs = tk[DonorRig] * usPerTick / frameCount;
                double worldUs = tk[DonorWorld] * usPerTick / frameCount;
                double motionUs = tk[DonorMotion] * usPerTick / frameCount;
                summary += Inv($" | donor {dN:0} poses {dUs:0.#} µs ({dNs:0} ns ea) = rig {rigUs:0.#} + world {worldUs:0.#} + motion {motionUs:0.#} µs");
            }
            // FORMATION SCAN, same shape and for the same reason (2026-08-23): `Formation` entered the top six at
            // 61.8 µs and the bucket mixes a throttled retry with a 12×/s walk over every army. Print the army counts
            // and the per-army cost so the answer is READ, not inferred. Silent when the formation axis isn't running.
            if (cl[FormScanSkip] + cl[FormScanOurs] > 0)
            {
                double fSkipUs = tk[FormScanSkip] * usPerTick / frameCount, fOursUs = tk[FormScanOurs] * usPerTick / frameCount;
                double fSkipN = cl[FormScanSkip] / (double)frameCount, fOursN = cl[FormScanOurs] / (double)frameCount;
                double fSkipNs = cl[FormScanSkip] > 0 ? tk[FormScanSkip] * usPerTick * 1000.0 / cl[FormScanSkip] : 0;
                double fOursNs = cl[FormScanOurs] > 0 ? tk[FormScanOurs] * usPerTick * 1000.0 / cl[FormScanOurs] : 0;
                double retryUs = tk[FormRetry] * usPerTick / frameCount;
                summary += Inv($" | armies {fSkipN:0} skipped {fSkipUs:0.#} µs ({fSkipNs:0} ns ea), {fOursN:0} ours {fOursUs:0.#} µs ({fOursNs:0} ns ea), retry {retryUs:0.#} µs");
            }
            // detail: every bucket except the total, sorted by cost, top 6, only those that ran
            var idx = new int[tk.Length - 1]; for (int i = 1; i < tk.Length; i++) idx[i - 1] = i;
            Array.Sort(idx, (a, b) => tk[b].CompareTo(tk[a]));
            var sb = new StringBuilder(); int shown = 0;
            foreach (var i in idx)
            {
                if (cl[i] == 0 || shown >= 6) continue;
                if (sb.Length > 0) sb.Append(", ");
                sb.Append(names[i]).Append(' ').Append(Inv($"{tk[i] * usPerTick / frameCount:0.#}")).Append(" µs");
                shown++;
            }
            detail = sb.ToString();
            return summary;
        }

        static string Inv(FormattableString s) => FormattableString.Invariant(s);
    }
}
