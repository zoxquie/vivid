using System.Reflection;

[assembly: AssemblyTitle(Vivid.AppInfo.Name)]
[assembly: AssemblyProduct(Vivid.AppInfo.Name)]
[assembly: AssemblyCompany(Vivid.AppInfo.Name)]
[assembly: AssemblyVersion(Vivid.AppInfo.Version + ".0")]
[assembly: AssemblyFileVersion(Vivid.AppInfo.Version + ".0")]

namespace Vivid
{
    public static class AppInfo
    {
        /// <summary>Release builds set this from the git tag (v1.3.0 → 1.3.0).</summary>
        public const string Version = "7.3.0";
        /// <summary>The name people see. Internally the app is still "Vivid" (assembly name, Vivid.exe
        /// release asset, settings folder, single-instance names) so older copies keep updating.</summary>
        public const string Name = "Batware";
        /// <summary>GitHub repository that hosts the releases the app updates from.</summary>
        public const string Repo = "zoxquie/batware";
        public const string Page = "https://github.com/" + Repo;
        /// <summary>The number of the app on Discord's developer page that the status goes by, or "" while there is none. It's a public name tag.</summary>
        public static readonly string DiscordId = "";
        /// <summary>What Windows calls the running program: the name of its file, which anyone can change.</summary>
        public static readonly string Exe = System.IO.Path.GetFileNameWithoutExtension(Assembly.GetEntryAssembly()?.Location ?? "Vivid.exe");
    }
}
