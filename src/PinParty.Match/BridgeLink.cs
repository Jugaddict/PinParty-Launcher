using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO.MemoryMappedFiles;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace PinParty.Match {
    /// <summary>
    /// Attaches PinPartyBridge.dll to one game window and exchanges commands and
    /// status through a small block of shared memory. The layout mirrors
    /// native/src/protocol.hpp.
    /// </summary>
    public sealed class BridgeLink : IGameLink {
        const int Size = 492, CommandAt = 20, StatusAt = 68;
        const uint Magic = 0x31425050, Version = 5;
        const int GetMessageHook = 3;
        static readonly string[] Phases = { "waiting", "menu", "choose-map", "loading", "choosing", "verifying", "playing", "finished", "failed" };
        static readonly string[] Errors = { null, "unsupported-build", "game-busy", "character-unavailable", "character-unavailable", "character-mismatch",
            "map-unavailable", "changed", "timeout", "timeout", "changed", "closed", "score-unavailable", "fault" };

        readonly MemoryMappedFile file;
        readonly MemoryMappedViewAccessor view;
        readonly int processId;
        uint round, beat;

        BridgeLink(int pid) {
            processId = pid;
            file = MemoryMappedFile.CreateOrOpen("Local\\PinPartyBridge-" + pid, Size);
            view = file.CreateViewAccessor(0, Size);
            if (view.ReadUInt32(0) != Magic) { view.Write(4, Version); view.Write(0, Magic); }
            beat = view.ReadUInt32(8);
        }

        /// <summary>Returns a link once the bridge has recognised the game, or null if this window is not the game.</summary>
        public static BridgeLink Attach(string dll, GameWindow target, string edition) {
            if (IntPtr.Size != 4) throw new InvalidOperationException("PinParty must run as a 32-bit program to reach these games.");
            var link = new BridgeLink(target.ProcessId);
            bool ok = false;
            IntPtr module = IntPtr.Zero, hook = IntPtr.Zero;
            try {
                if (link.view.ReadUInt32(12) == 0) {
                    module = LoadLibrary(dll);
                    if (module == IntPtr.Zero) throw new Win32Exception();
                    IntPtr entry = GetProcAddress(module, "PinPartyHook");
                    if (entry == IntPtr.Zero) throw new Win32Exception();
                    hook = SetWindowsHookEx(GetMessageHook, entry, module, target.ThreadId);
                    if (hook == IntPtr.Zero) throw new Win32Exception();
                    for (int i = 0; i < 100 && link.view.ReadUInt32(12) == 0; i++) {
                        PostMessage(target.Handle, 0, IntPtr.Zero, IntPtr.Zero);
                        Thread.Sleep(50);
                        if (link.Phase == 8) return null; // the bridge looked and did not recognise it
                    }
                }
                ok = link.view.ReadUInt32(12) == (edition == "nights" ? 2u : 1u);
                return ok ? link : null;
            } finally {
                // The bridge stays loaded by itself, so the hook is only needed for a moment.
                if (hook != IntPtr.Zero) UnhookWindowsHookEx(hook);
                if (module != IntPtr.Zero) FreeLibrary(module);
                if (!ok) link.Dispose();
            }
        }

        uint Phase { get { return view.ReadUInt32(StatusAt + 8); } }

        public bool Alive {
            get { try { using (var p = Process.GetProcessById(processId)) return !p.HasExited; } catch (ArgumentException) { return false; } }
        }

        public void Begin(RoundAssignment r) {
            round = unchecked((uint)Environment.TickCount) | 1; // a fresh number for each start, never 0
            Send(round, r);
        }
        public void Stop() { round = 0; Send(0, null); }

        void Send(uint id, RoundAssignment r) {
            uint sequence = view.ReadUInt32(CommandAt) & ~1u;
            view.Write(CommandAt, sequence + 1);
            Thread.MemoryBarrier();
            view.Write(CommandAt + 4, id);
            if (r != null) {
                view.Write(CommandAt + 8, r.Game == "nights" ? 2u : 1u);
                view.Write(CommandAt + 12, r.Stage);
                view.Write(CommandAt + 16, r.Slot);
                var name = new byte[24];
                Encoding.ASCII.GetBytes(r.Character, 0, Math.Min(r.Character.Length, 23), name, 0);
                view.WriteArray(CommandAt + 20, name, 0, name.Length);
                view.Write(CommandAt + 44, r.ByHand ? 1u : 0u);
            }
            Thread.MemoryBarrier();
            view.Write(CommandAt, sequence + 2);
        }

        /// <summary>The bridge's latest status, or null while it has nothing new for this round.</summary>
        public RoundStatus Read() {
            view.Write(8, ++beat); // tells the bridge PinParty is still running
            for (int attempt = 0; attempt < 5; attempt++) {
                uint before = view.ReadUInt32(StatusAt);
                Thread.MemoryBarrier();
                var data = new uint[9];
                view.ReadArray(StatusAt, data, 0, 9);
                Thread.MemoryBarrier();
                if ((before & 1) != 0 || view.ReadUInt32(StatusAt) != before) { Thread.Sleep(1); continue; }
                if (round == 0 || data[1] != round || data[2] >= Phases.Length || data[2] == 0) return null;
                int score = unchecked((int)data[5]);
                return new RoundStatus {
                    Phase = Phases[data[2]], Error = data[3] < Errors.Length ? Errors[data[3]] : "fault",
                    MapConfirmed = (data[4] & 1) != 0, CharacterConfirmed = (data[4] & 2) != 0, Experimental = (data[4] & 4) != 0, CountingBonuses = (data[4] & 8) != 0,
                    Score = score < 0 ? (int?)null : score, Final = data[2] == 7
                };
            }
            return null;
        }

        /// <summary>Raw readings for the real-game check: stage, slot and green-peg power.</summary>
        public string Details {
            get { return "stage=" + view.ReadInt32(StatusAt + 24) + " slot=" + view.ReadInt32(StatusAt + 28) + " power=" + view.ReadInt32(StatusAt + 32); }
        }

        /// <summary>Characters shown, one pressed, active, green pegs hit, mini Akaris dropped, let go, failed, mini failed.</summary>
        public int[] Counters { get { var c = new int[8]; view.ReadArray(104, c, 0, 8); return c; } }
        /// <summary>How many memory errors the game has had since PinParty connected.</summary>
        public int Faults { get { return view.ReadInt32(152); } }
        public string FaultDetails {
            get {
                return "at " + Hex(156, 1) + " access " + Hex(160, 1) + " target " + Hex(164, 1) + Environment.NewLine +
                    "    eax ebx ecx edx esi edi ebp esp flags: " + Hex(168, 9) + Environment.NewLine +
                    "    stack: " + Hex(204, 16) + Environment.NewLine + "    code from 8 bytes before: " + Hex(268, 8);
            }
        }
        /// <summary>First bytes of the four game functions custom characters depend on, to confirm how they take their values.</summary>
        public string FunctionStart(int index) { return Hex(300 + 48 * index, 12); }
        string Hex(int at, int count) {
            var text = new StringBuilder();
            for (int i = 0; i < count; i++) text.Append(view.ReadUInt32(at + 4 * i).ToString("X8")).Append(' ');
            return text.ToString().TrimEnd();
        }
        /// <summary>Board state, the original character's power, and the last click in the picker.</summary>
        public string Readings { get { var r = new int[4]; view.ReadArray(136, r, 0, 4); return "state " + r[0] + ", power " + r[1] + ", click " + r[2] + "," + r[3]; } }

        public void Dispose() { view.Dispose(); file.Dispose(); }

        [DllImport("kernel32", SetLastError = true, CharSet = CharSet.Unicode)] static extern IntPtr LoadLibrary(string path);
        [DllImport("kernel32", SetLastError = true)] static extern bool FreeLibrary(IntPtr module);
        [DllImport("kernel32", SetLastError = true, CharSet = CharSet.Ansi)] static extern IntPtr GetProcAddress(IntPtr module, string name);
        [DllImport("user32", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int kind, IntPtr entry, IntPtr module, uint thread);
        [DllImport("user32", SetLastError = true)] static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32", SetLastError = true)] static extern bool PostMessage(IntPtr window, uint message, IntPtr w, IntPtr l);
    }

    public sealed class GameWindow {
        // Steam starts the first two. They unpack and run PopCap's own popcapgame1.exe.
        static readonly string[] Programs = { "PeggleNights", "Peggle", "popcapgame1" };
        public IntPtr Handle;
        public int ProcessId;
        public uint ThreadId;

        public static List<GameWindow> Find() {
            var found = new List<GameWindow>();
            EnumWindows((h, _) => {
                var title = new StringBuilder(128);
                GetWindowText(h, title, title.Capacity);
                if (!IsWindowVisible(h) || title.ToString().IndexOf("Peggle", StringComparison.OrdinalIgnoreCase) < 0) return true;
                int pid;
                uint thread = GetWindowThreadProcessId(h, out pid);
                try {
                    using (var p = Process.GetProcessById(pid))
                        if (Array.Exists(Programs, x => x.Equals(p.ProcessName, StringComparison.OrdinalIgnoreCase)))
                            found.Add(new GameWindow { Handle = h, ProcessId = pid, ThreadId = thread });
                } catch (ArgumentException) { } // it closed in the meantime
                return true;
            }, IntPtr.Zero);
            return found;
        }

        delegate bool Visit(IntPtr window, IntPtr state);
        [DllImport("user32")] static extern bool EnumWindows(Visit visit, IntPtr state);
        [DllImport("user32")] static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr window, StringBuilder text, int length);
        [DllImport("user32")] static extern uint GetWindowThreadProcessId(IntPtr window, out int process);
    }
}
