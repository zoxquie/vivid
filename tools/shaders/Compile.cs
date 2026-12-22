// Compiles assets/shaders/backdrops.hlsl into assets/shaders.bin with Microsoft's d3dcompiler_47.dll.
// Run through tools/shaders/build.sh. Only needed after changing the .hlsl file; the result is committed.
using System; using System.IO; using System.IO.Compression; using System.Runtime.InteropServices; using System.Text; using System.Text.RegularExpressions;
static class Compile
{
    [DllImport("d3dcompiler_47.dll", CallingConvention = CallingConvention.StdCall)]
    static extern int D3DCompile(byte[] src, IntPtr len, string name, IntPtr defs, IntPtr inc, string entry, string target, uint f1, uint f2, out IntPtr code, out IntPtr err);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate IntPtr Get(IntPtr self);
    static byte[] Bytes(IntPtr blob)
    {
        IntPtr vt = Marshal.ReadIntPtr(blob); T F<T>(int i) where T : class => (T)(object)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(vt, i * IntPtr.Size), typeof(T));
        var b = new byte[(int)F<Get>(4)(blob)]; Marshal.Copy(F<Get>(3)(blob), b, 0, b.Length); return b;
    }
    static int Main(string[] a)
    {
        var src = File.ReadAllBytes(a[0]); int bad = 0; var ms = new MemoryStream();
        using (var w = new BinaryWriter(ms, Encoding.UTF8, true))
        {
            var names = new System.Collections.Generic.List<string> { "VS_Full" };
            foreach (Match m in Regex.Matches(Encoding.UTF8.GetString(src), @"float4 (PS_\w+)\(V i\)")) names.Add(m.Groups[1].Value);
            w.Write(names.Count);
            foreach (var n in names)
            {
                int hr = D3DCompile(src, (IntPtr)src.Length, "backdrops.hlsl", IntPtr.Zero, IntPtr.Zero, n, n[0] == 'V' ? "vs_4_0" : "ps_4_0", 1 << 15, 0, out var code, out var err);
                if (hr != 0) { bad++; Console.WriteLine(n + ": " + (err == IntPtr.Zero ? hr.ToString("x") : Encoding.ASCII.GetString(Bytes(err)))); w.Write(n); w.Write(0); continue; }
                var b = Bytes(code); w.Write(n); w.Write(b.Length); w.Write(b); Console.WriteLine(n + " " + b.Length);
            }
        }
        if (bad > 0) return 1;
        using (var f = File.Create(a[1])) using (var z = new GZipStream(f, CompressionLevel.Optimal)) { ms.Position = 0; ms.CopyTo(z); }
        return 0;
    }
}
