using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace Vivid
{
    /// <summary>The few newer Windows parts this app talks to: the "now playing" panel and removing Store apps. Call from a background thread.</summary>
    static unsafe class WinRt
    {
        [DllImport("combase.dll")] static extern int RoInitialize(int kind);
        [DllImport("combase.dll")] static extern int RoGetActivationFactory(IntPtr name, ref Guid id, out IntPtr factory);
        [DllImport("combase.dll")] static extern int RoActivateInstance(IntPtr name, out IntPtr o);
        [DllImport("combase.dll", CharSet = CharSet.Unicode)] static extern int WindowsCreateString(string s, int length, out IntPtr h);
        [DllImport("combase.dll")] static extern int WindowsDeleteString(IntPtr h);
        [DllImport("combase.dll")] static extern IntPtr WindowsGetStringRawBuffer(IntPtr h, out uint length);

        public static void Start() => RoInitialize(1); // already started is fine
        public static IntPtr Fn(IntPtr o, int i) => ((IntPtr*)*(IntPtr*)o)[i];
        public static void Check(int hr, string what) { if (hr < 0) throw new COMException(what + " 0x" + hr.ToString("X8"), hr); }
        public static void Free(ref IntPtr o) { if (o != IntPtr.Zero) Marshal.Release(o); o = IntPtr.Zero; }

        static T Named<T>(string name, Func<IntPtr, T> use) { Check(WindowsCreateString(name, name.Length, out IntPtr h), "text"); try { return use(h); } finally { WindowsDeleteString(h); } }
        public static IntPtr Factory(string name, Guid id) => Named(name, h => { Check(RoGetActivationFactory(h, ref id, out IntPtr f), name); return f; });
        public static IntPtr Create(string name) => Named(name, h => { Check(RoActivateInstance(h, out IntPtr o), name); return o; });

        /// <summary>Calls number "i" with one text and gives back what it returns.</summary>
        public static IntPtr CallText(IntPtr o, int i, string text) => Named(text, h => { IntPtr r = IntPtr.Zero; Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr*, int>)Fn(o, i))(o, h, &r), "call"); return r; });
        /// <summary>Calls number "i", which hands back an object. Zero when there is none.</summary>
        public static IntPtr Get(IntPtr o, int i) { IntPtr r = IntPtr.Zero; Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int>)Fn(o, i))(o, &r), "call"); return r; }
        public static int GetInt(IntPtr o, int i) { int r = 0; Check(((delegate* unmanaged[Stdcall]<IntPtr, int*, int>)Fn(o, i))(o, &r), "call"); return r; }
        public static string GetText(IntPtr o, int i)
        {
            IntPtr h = Get(o, i); if (h == IntPtr.Zero) return "";
            try { var p = WindowsGetStringRawBuffer(h, out uint n); return p == IntPtr.Zero ? "" : Marshal.PtrToStringUni(p, (int)n); } finally { WindowsDeleteString(h); }
        }

        /// <summary>Waits for something Windows does in the background. 0 when it worked, otherwise its error (1: took too long).</summary>
        public static int Wait(IntPtr op, int ms)
        {
            var id = new Guid("00000036-0000-0000-C000-000000000046"); IntPtr info = IntPtr.Zero;
            Check(((delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, int>)Fn(op, 0))(op, &id, &info), "wait");
            try
            {
                for (int t = 0; ; t += 15)
                {
                    int s = GetInt(info, 7); if (s == 1) return 0;
                    if (s > 1) { int e = GetInt(info, 8); return e == 0 ? -1 : e; }
                    if (t > ms) return 1; Thread.Sleep(15);
                }
            }
            finally { Free(ref info); }
        }
    }
}
