using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace Vivid
{
    /// <summary>
    /// The little bit of Direct3D 11 this app needs, called directly so nothing has to be installed or shipped.
    /// Every call except creation happens on the compositor's own thread.
    /// </summary>
    public sealed unsafe class Gpu : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct SwapDesc { public uint W, H, Num, Den, Format, Order, Scaling, Samples, Quality, Usage, Count; public IntPtr Window; public int Windowed; public uint Effect, Flags; }
        [StructLayout(LayoutKind.Sequential)] struct TexDesc { public uint W, H, Mips, Array, Format, Samples, Quality, Usage, Bind, Cpu, Misc; }
        [StructLayout(LayoutKind.Sequential)] struct BufDesc { public uint Bytes, Usage, Bind, Cpu, Misc, Stride; }
        [StructLayout(LayoutKind.Sequential)] struct SampDesc { public uint Filter, U, V, W; public float Bias; public uint Aniso, Cmp; public float B0, B1, B2, B3, Min, Max; }
        [StructLayout(LayoutKind.Sequential)] struct Box { public uint L, T, F, R, B, K; }
        [StructLayout(LayoutKind.Sequential)] struct Viewport { public float X, Y, W, H, Min, Max; }
        [StructLayout(LayoutKind.Sequential)] struct Mapped { public IntPtr Data; public uint Row, Depth; }

        [DllImport("d3d11.dll")]
        static extern int D3D11CreateDeviceAndSwapChain(IntPtr adapter, int driver, IntPtr software, uint flags, int[] levels, uint n, uint sdk, ref SwapDesc desc, out IntPtr swap, out IntPtr device, out int level, out IntPtr context);

        IntPtr dev, ctx, swap, vs, back, sampler;
        public int Width, Height;
        const uint BGRA = 87, HALF = 10, RT = 0x20, SRV = 8;

        public sealed class Tex { public IntPtr T, View, Target; public int W, H; public uint Format; }

        static IntPtr Fn(IntPtr o, int i) => ((IntPtr*)*(IntPtr*)o)[i];
        static void Check(int hr, string what) { if (hr < 0) throw new InvalidOperationException(what + " 0x" + hr.ToString("X8")); }
        static void Free(ref IntPtr o) { if (o != IntPtr.Zero) Marshal.Release(o); o = IntPtr.Zero; }

        public Gpu(IntPtr window, int w, int h)
        {
            Width = Math.Max(1, w); Height = Math.Max(1, h);
            // copy-style presenting: it works together with ordinary controls like the text box
            var d = new SwapDesc { W = (uint)Width, H = (uint)Height, Format = BGRA, Samples = 1, Usage = RT, Count = 1, Window = window, Windowed = 1 };
            Check(D3D11CreateDeviceAndSwapChain(IntPtr.Zero, 1, IntPtr.Zero, 0x20, new[] { 0xb000, 0xa100, 0xa000 }, 3, 7, ref d, out swap, out dev, out _, out ctx), "device");
            try
            {
                NoAltEnter(window);
                Polite();
                MakeBack();
                Basics();
            }
            catch { Dispose(); throw; }
        }

        void Basics()
        {
            {
                fixed (byte* b = Code["VS_Full"])
                fixed (IntPtr* o = &vs) Check(((delegate* unmanaged[Stdcall]<IntPtr, byte*, IntPtr, IntPtr, IntPtr*, int>)Fn(dev, 12))(dev, b, (IntPtr)Code["VS_Full"].Length, IntPtr.Zero, o), "vertex shader");
                var s = new SampDesc { Filter = 0x15, U = 3, V = 3, W = 3, Aniso = 1, Cmp = 1, Max = float.MaxValue }; // smooth, clamped
                fixed (IntPtr* o = &sampler) Check(((delegate* unmanaged[Stdcall]<IntPtr, SampDesc*, IntPtr*, int>)Fn(dev, 23))(dev, &s, o), "sampler");
            }
        }

        // ---------------- without a window: used for clips ----------------

        [DllImport("d3d11.dll")]
        static extern int D3D11CreateDevice(IntPtr adapter, int driver, IntPtr software, uint flags, int[] levels, uint n, uint sdk, out IntPtr device, out int level, out IntPtr context);
        [StructLayout(LayoutKind.Sequential)] struct TargetDesc { public uint Format, Kind, Mip, A, B; }

        /// <summary>On the graphics card a monitor is connected to. Several threads may use this one.</summary>
        public Gpu(IntPtr adapter)
        {
            int hr = D3D11CreateDevice(adapter, 0, IntPtr.Zero, 0x820, new[] { 0xb000, 0xa100, 0xa000 }, 3, 7, out dev, out _, out ctx); // 0x800: can work with video
            if (hr < 0) Check(D3D11CreateDevice(adapter, 0, IntPtr.Zero, 0x20, new[] { 0xb000, 0xa100, 0xa000 }, 3, 7, out dev, out _, out ctx), "device");
            try
            {
                var id = new Guid("9B7E4E00-342C-4106-A19F-4F2704F689F0"); IntPtr m = IntPtr.Zero;
                if (((delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, int>)Fn(ctx, 0))(ctx, &id, &m) >= 0 && m != IntPtr.Zero) { ((delegate* unmanaged[Stdcall]<IntPtr, int, int>)Fn(m, 5))(m, 1); Marshal.Release(m); }
                id = new Guid("77db970f-6276-48ba-ba28-070143b4392c"); IntPtr d = IntPtr.Zero;
                // a tiny job that must not wait behind a game that keeps the card fully busy
                if (((delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, int>)Fn(dev, 0))(dev, &id, &d) >= 0 && d != IntPtr.Zero) { ((delegate* unmanaged[Stdcall]<IntPtr, int, int>)Fn(d, 10))(d, 7); Marshal.Release(d); }
                Basics();
            }
            catch { Dispose(); throw; }
        }
        public IntPtr Device => dev;
        public const uint R8 = 61, RG8 = 49, NV12 = 103;

        /// <summary>A texture in another format that can be drawn into.</summary>
        public Tex Surface(int w, int h, uint format)
        {
            var d = new TexDesc { W = (uint)w, H = (uint)h, Mips = 1, Array = 1, Format = format, Samples = 1, Bind = RT | (format == NV12 ? 0 : SRV) }; IntPtr p = IntPtr.Zero;
            Check(((delegate* unmanaged[Stdcall]<IntPtr, TexDesc*, IntPtr, IntPtr*, int>)Fn(dev, 5))(dev, &d, IntPtr.Zero, &p), "surface");
            var t = new Tex { W = w, H = h, Format = format, T = p }; if (format != NV12) t.Target = TargetOf(p); return t;
        }
        /// <summary>One layer of a video texture: brightness, or color at half the size.</summary>
        public Tex Plane(Tex nv12, bool color)
        {
            var d = new TargetDesc { Format = color ? RG8 : R8, Kind = 4 }; IntPtr v = IntPtr.Zero;
            Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, TargetDesc*, IntPtr*, int>)Fn(dev, 9))(dev, nv12.T, &d, &v), "plane");
            return new Tex { W = color ? nv12.W / 2 : nv12.W, H = color ? nv12.H / 2 : nv12.H, Target = v, Format = d.Format };
        }
        public IntPtr Staging(Tex like)
        {
            var d = new TexDesc { W = (uint)like.W, H = (uint)like.H, Mips = 1, Array = 1, Format = like.Format, Samples = 1, Usage = 3, Cpu = 0x20000 }; IntPtr p = IntPtr.Zero;
            Check(((delegate* unmanaged[Stdcall]<IntPtr, TexDesc*, IntPtr, IntPtr*, int>)Fn(dev, 5))(dev, &d, IntPtr.Zero, &p), "staging"); return p;
        }
        public void CopyRaw(IntPtr to, IntPtr from) => ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, void>)Fn(ctx, 47))(ctx, to, from);
        public void ReadRows(IntPtr staging, byte* to, int rowBytes, int rows)
        {
            Mapped m; Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, uint, uint, Mapped*, int>)Fn(ctx, 14))(ctx, staging, 0, 1, 0, &m), "read");
            for (int y = 0; y < rows; y++) Buffer.MemoryCopy((byte*)m.Data + y * m.Row, to + y * rowBytes, rowBytes, rowBytes);
            ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, void>)Fn(ctx, 15))(ctx, staging, 0);
        }
        public void Flush() => ((delegate* unmanaged[Stdcall]<IntPtr, void>)Fn(ctx, 111))(ctx);

        /// <summary>Windows would otherwise turn Alt+Enter into full screen.</summary>
        void NoAltEnter(IntPtr window)
        {
            var id = new Guid("7b7166ec-21c7-44ae-b21a-c9ae321ae369"); IntPtr f = IntPtr.Zero;
            if (((delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, int>)Fn(swap, 6))(swap, &id, &f) < 0 || f == IntPtr.Zero) return;
            ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, int>)Fn(f, 8))(f, window, 3);
            Marshal.Release(f);
        }

        /// <summary>Anything else that uses the graphics card goes first.</summary>
        void Polite()
        {
            var id = new Guid("77db970f-6276-48ba-ba28-070143b4392c"); IntPtr d = IntPtr.Zero;
            if (((delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, int>)Fn(dev, 0))(dev, &id, &d) < 0 || d == IntPtr.Zero) return;
            ((delegate* unmanaged[Stdcall]<IntPtr, int, int>)Fn(d, 10))(d, -4);
            ((delegate* unmanaged[Stdcall]<IntPtr, uint, int>)Fn(d, 12))(d, 1);
            Marshal.Release(d);
        }

        void MakeBack()
        {
            var id = new Guid("6f15aaf2-d208-4e89-9ab4-489535d34f9c"); IntPtr t = IntPtr.Zero;
            Check(((delegate* unmanaged[Stdcall]<IntPtr, uint, Guid*, IntPtr*, int>)Fn(swap, 9))(swap, 0, &id, &t), "back buffer");
            back = TargetOf(t);
            Marshal.Release(t);
        }
        IntPtr TargetOf(IntPtr tex) { IntPtr v = IntPtr.Zero; Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, IntPtr*, int>)Fn(dev, 9))(dev, tex, IntPtr.Zero, &v), "target"); return v; }

        public void Resize(int w, int h)
        {
            w = Math.Max(1, w); h = Math.Max(1, h);
            if (w == Width && h == Height) return;
            Target(null);
            ((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, IntPtr, void>)Fn(ctx, 33))(ctx, 0, null, IntPtr.Zero);
            Free(ref back);
            Check(((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, uint, uint, uint, int>)Fn(swap, 13))(swap, 0, (uint)w, (uint)h, 0, 0), "resize");
            Width = w; Height = h;
            MakeBack();
        }

        /// <summary>A texture. "target": can be drawn into; "small": also keeps smaller, blurrier copies of itself.</summary>
        public Tex Texture(int w, int h, bool target = false, bool small = false, bool deep = false)
        {
            w = Math.Max(1, w); h = Math.Max(1, h);
            var d = new TexDesc { W = (uint)w, H = (uint)h, Mips = small ? 0u : 1u, Array = 1, Format = deep ? HALF : BGRA, Samples = 1, Bind = SRV | (target ? RT : 0), Misc = small ? 1u : 0 };
            var t = new Tex { W = w, H = h, Format = d.Format };
            IntPtr p = IntPtr.Zero, v = IntPtr.Zero;
            Check(((delegate* unmanaged[Stdcall]<IntPtr, TexDesc*, IntPtr, IntPtr*, int>)Fn(dev, 5))(dev, &d, IntPtr.Zero, &p), "texture");
            t.T = p;
            Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, IntPtr*, int>)Fn(dev, 7))(dev, p, IntPtr.Zero, &v), "view");
            t.View = v;
            if (target) t.Target = TargetOf(p);
            return t;
        }
        public void Free(Tex t) { if (t == null) return; Free(ref t.Target); Free(ref t.View); Free(ref t.T); }

        public void Upload(Tex t, IntPtr pixels, int stride, int x, int y, int w, int h)
        {
            var b = new Box { L = (uint)x, T = (uint)y, R = (uint)(x + w), B = (uint)(y + h), K = 1 };
            ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, Box*, IntPtr, uint, uint, void>)Fn(ctx, 48))(ctx, t.T, 0, &b, pixels + y * stride + x * 4, (uint)stride, 0);
        }
        public void Copy(Tex to, Tex from) => ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, void>)Fn(ctx, 47))(ctx, to.T, from.T);
        public void Blur(Tex t) => ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, void>)Fn(ctx, 54))(ctx, t.View);

        public IntPtr Shader(string name)
        {
            IntPtr s = IntPtr.Zero; var c = Code[name];
            fixed (byte* b = c) Check(((delegate* unmanaged[Stdcall]<IntPtr, byte*, IntPtr, IntPtr, IntPtr*, int>)Fn(dev, 15))(dev, b, (IntPtr)c.Length, IntPtr.Zero, &s), name);
            return s;
        }

        public IntPtr Constants(int floats)
        {
            var d = new BufDesc { Bytes = (uint)floats * 4, Bind = 4 }; IntPtr b = IntPtr.Zero;
            Check(((delegate* unmanaged[Stdcall]<IntPtr, BufDesc*, IntPtr, IntPtr*, int>)Fn(dev, 3))(dev, &d, IntPtr.Zero, &b), "constants");
            return b;
        }
        public void Set(IntPtr buffer, float[] v) { fixed (float* p = v) ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, Box*, void*, uint, uint, void>)Fn(ctx, 48))(ctx, buffer, 0, null, p, 0, 0); }

        /// <summary>Everything drawn next goes here; null is the window.</summary>
        public void Target(Tex t)
        {
            // a texture can't be read while it's drawn into
            var none = stackalloc IntPtr[4]; for (int i = 0; i < 4; i++) none[i] = IntPtr.Zero;
            ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, void>)Fn(ctx, 8))(ctx, 0, 4, none);
            IntPtr rt = t == null ? back : t.Target;
            ((delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, IntPtr, void>)Fn(ctx, 33))(ctx, 1, &rt, IntPtr.Zero);
            var vp = new Viewport { W = t?.W ?? Width, H = t?.H ?? Height, Max = 1 };
            ((delegate* unmanaged[Stdcall]<IntPtr, uint, Viewport*, void>)Fn(ctx, 44))(ctx, 1, &vp);
        }

        public void Draw(IntPtr shader, IntPtr c0, IntPtr c1, params Tex[] textures)
        {
            var cb = stackalloc IntPtr[2]; cb[0] = c0; cb[1] = c1;
            var tv = stackalloc IntPtr[4]; for (int i = 0; i < 4; i++) tv[i] = i < textures.Length && textures[i] != null ? textures[i].View : IntPtr.Zero;
            IntPtr s = sampler;
            ((delegate* unmanaged[Stdcall]<IntPtr, uint, void>)Fn(ctx, 24))(ctx, 4);
            ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr*, uint, void>)Fn(ctx, 11))(ctx, vs, null, 0);
            ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr*, uint, void>)Fn(ctx, 9))(ctx, shader, null, 0);
            ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, void>)Fn(ctx, 16))(ctx, 0, 2, cb);
            ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, void>)Fn(ctx, 10))(ctx, 0, 1, &s);
            ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, IntPtr*, void>)Fn(ctx, 8))(ctx, 0, 4, tv);
            ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, void>)Fn(ctx, 13))(ctx, 3, 0);
        }

        /// <summary>Puts the frame on screen, in step with the monitor. Returns false while the window is completely covered.</summary>
        public bool Present(int every)
        {
            int hr = ((delegate* unmanaged[Stdcall]<IntPtr, uint, uint, int>)Fn(swap, 8))(swap, (uint)every, 0);
            Check(hr, "present");
            return hr != 0x087A0001;
        }

        /// <summary>Asks the card to do our small jobs between the game's big ones, so a busy card doesn't skip pictures.</summary>
        public void Hurry()
        {
            var id = new Guid("54ec77fa-1377-44e6-8c32-88fd5f44c84c"); IntPtr d = IntPtr.Zero; if (((delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, int>)((IntPtr*)*(IntPtr*)dev)[0])(dev, &id, &d) < 0 || d == IntPtr.Zero) return;
            ((delegate* unmanaged[Stdcall]<IntPtr, int, int>)((IntPtr*)*(IntPtr*)d)[10])(d, 5); Marshal.Release(d);
        }
        /// <summary>The pixels of a texture that was drawn into.</summary>
        public int[] ReadBack(Tex t)
        {
            var d = new TexDesc { W = (uint)t.W, H = (uint)t.H, Mips = 1, Array = 1, Format = t.Format, Samples = 1, Usage = 3, Cpu = 0x20000 }; IntPtr s = IntPtr.Zero;
            Check(((delegate* unmanaged[Stdcall]<IntPtr, TexDesc*, IntPtr, IntPtr*, int>)Fn(dev, 5))(dev, &d, IntPtr.Zero, &s), "staging");
            try
            {
                ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, IntPtr, void>)Fn(ctx, 47))(ctx, s, t.T);
                Mapped m; Check(((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, uint, uint, Mapped*, int>)Fn(ctx, 14))(ctx, s, 0, 1, 0, &m), "read");
                var px = new int[t.W * t.H];
                for (int y = 0; y < t.H; y++) Marshal.Copy(m.Data + (int)(y * m.Row), px, y * t.W, t.W);
                ((delegate* unmanaged[Stdcall]<IntPtr, IntPtr, uint, void>)Fn(ctx, 15))(ctx, s, 0);
                return px;
            }
            finally { Marshal.Release(s); }
        }

        public static void Release(IntPtr o) { if (o != IntPtr.Zero) Marshal.Release(o); }

        public void Dispose()
        {
            if (ctx != IntPtr.Zero) ((delegate* unmanaged[Stdcall]<IntPtr, void>)Fn(ctx, 110))(ctx); // let go of everything it holds
            Free(ref sampler); Free(ref vs); Free(ref back); Free(ref swap); Free(ref ctx); Free(ref dev);
        }

        // ---------------- the compiled shaders ----------------

        static Dictionary<string, byte[]> code;
        public static Dictionary<string, byte[]> Code
        {
            get
            {
                if (code != null) return code;
                var d = new Dictionary<string, byte[]>();
                using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("shaders.bin"))
                using (var z = new GZipStream(s, CompressionMode.Decompress))
                using (var r = new BinaryReader(z, Encoding.UTF8))
                    for (int n = r.ReadInt32(); n > 0; n--) { string k = r.ReadString(); d[k] = r.ReadBytes(r.ReadInt32()); }
                return code = d;
            }
        }
    }
}
