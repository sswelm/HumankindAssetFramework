// CameraSessions.cs — which map view belongs to which running game, and which captured view may still be written.
//
// The bookkeeping of CameraPersistPatch.cs, without a hook, a file or a game type in it (2026-12-26), so
// Tests/CameraPersistTests.cs can drive it: a session per Sandbox (held weakly), the view the next start opens on
// (Pending), the view the next save keeps (Live), and the generation that a change of the setting moves on.
// Until this date these lines stood inside the hooks, where only a Unity-mode game drill reached them (not run on a
// push): a view published after the user had switched the feature off, a load that kept the session of the game
// before it, and a load that forgot its own view each passed the whole unit suite.
//
// THREADS. Sandbox.Save and Sandbox.Load run on the simulation thread; the start hooks, the sampling tick and the F8
// box on the main thread. Two locks, taken in one order only (viewLock, then the map's own):
//   viewLock    every read and write of a Session's fields, the generation, and the PUBLICATION of a side-file:
//               Invalidate takes it too, so a switch of the setting and a publication cannot interleave.
//   the map     WeakKeyed's own lock, inside its calls. The session's removal (Load) and the map's GetValue run OUTSIDE viewLock; Capture
//               looks the session up INSIDE it, as the hook always did.
// `enabled` (the setting) is read inside viewLock wherever the hook read it there.
using System;

namespace HumankindAssetFramework
{
    internal sealed class CameraSessions
    {
        internal sealed class Session
        {
            internal CameraView Live;
            internal long LiveGeneration;
            internal CameraView Pending;
        }

        // The view one save keeps, taken when the save begins.
        internal sealed class Capture
        {
            internal readonly CameraView View;
            internal readonly long Generation;
            internal string Identity;

            internal Capture(CameraView view, long generation)
            {
                View = view;
                Generation = generation;
            }
        }

        // A reload starts a fresh Sandbox even when it has the same campaign GUID. Weak keys let abandoned loads expire.
        readonly WeakKeyed<Session> sessions = new WeakKeyed<Session>();
        // Protects Session fields and serializes config invalidation with sidecar publication.
        readonly object viewLock = new object();
        readonly Func<bool> enabled;
        long generation;

        internal CameraSessions(Func<bool> enabled) { this.enabled = enabled; }

        // The setting changed: no view sampled or captured before now may be written.
        internal void Invalidate()
        {
            lock (viewLock) generation++;
        }

        // ---------------- SAVE (simulation thread) ----------------
        /// <summary>The view this save keeps, or null: the setting is off, the game has no session, or its last
        /// sampled view is from before a change of the setting.</summary>
        internal Capture CaptureFor(object key, bool keepHeading = true)
        {
            lock (viewLock)
            {
                if (!enabled() || !sessions.TryGetValue(key, out var session)) return null;
                if (session.Live == null || session.LiveGeneration != generation) return null;
                // A rotation toggle can arrive between samples. Keep the point and zoom from the last sample.
                return new Capture(keepHeading ? session.Live : session.Live.Straight(), generation);
            }
        }

        // Caller holds viewLock. A save that began before a toggle must not publish after it.
        bool CanPublish(Capture capture) => enabled() && capture.Generation == generation;

        /// <summary>Whether the capture may still be written. Asked before the staging file is made.</summary>
        internal bool MayPublish(Capture capture)
        {
            lock (viewLock) return CanPublish(capture);
        }

        /// <summary>Runs <paramref name="write"/> (the move of the staged file onto the side-file) if the capture may
        /// still be written, under the lock a change of the setting takes: either the switch came first and nothing
        /// is written, or the file is in place before the switch is counted.</summary>
        internal bool Publish(Capture capture, Action write)
        {
            lock (viewLock)
            {
                if (!CanPublish(capture)) return false;
                write();
                return true;
            }
        }

        // ---------------- LOAD (simulation thread) ----------------
        /// <summary>A save is being loaded into this game. Whatever session the game had is dropped FIRST (its Live
        /// view is of the presentation before the load); then <paramref name="read"/> finds the view to open on, and
        /// only a view makes a session. A read that throws leaves the game with no session.</summary>
        internal void Load(object key, Func<CameraView> read)
        {
            sessions.Remove(key);
            var view = read();
            if (view == null) return;
            var session = sessions.GetValue(key, _ => new Session());
            lock (viewLock) session.Pending = view;
        }

        // ---------------- START (main thread) ----------------
        /// <summary>The view to open on, left in place: the move behind the loading screen comes before the start.</summary>
        internal CameraView PendingFor(object key)
        {
            if (!sessions.TryGetValue(key, out var session)) return null;
            lock (viewLock) return session.Pending;
        }

        /// <summary>The game appears: its session (made now if a new game), the view to open on — taken, so it opens
        /// one start only — and the generation that start belongs to.</summary>
        internal Session Start(object key, out CameraView pending, out long startGeneration)
        {
            var session = sessions.GetValue(key, _ => new Session());
            lock (viewLock)
            {
                startGeneration = generation;
                pending = session.Pending;
                session.Pending = null;
            }
            return session;
        }

        // ---------------- SAMPLING (main thread) ----------------
        /// <summary>False while the setting is off; else the generation a view sampled now belongs to.</summary>
        internal bool TryGeneration(out long current)
        {
            lock (viewLock)
            {
                current = generation;
                return enabled();
            }
        }

        internal bool TryGet(object key, out Session session) => sessions.TryGetValue(key, out session);

        internal void SetLive(Session session, CameraView view, long viewGeneration)
        {
            lock (viewLock)
            {
                session.Live = view;
                session.LiveGeneration = viewGeneration;
            }
        }
    }
}
