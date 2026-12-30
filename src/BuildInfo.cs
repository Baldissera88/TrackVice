namespace TrackVice
{
    using System;
    using System.Globalization;
    using System.IO;
    using System.Reflection;

    // When this TrackVice was built. build.sh and build.ps1 write the day into the assembly (AssemblyMetadata
    // "BuildDate"), so About and the support text never show the day of some earlier release.
    public static class BuildInfo
    {
        public const string Key = "BuildDate";
        public const string Format = "d MMMM yyyy";

        // "30 December 2026", or "" when nothing says it.
        public static string DateOf(Assembly a)
        {
            try
            {
                foreach (CustomAttributeData d in a.GetCustomAttributesData())
                {
                    if (d.Constructor.DeclaringType.FullName != "System.Reflection.AssemblyMetadataAttribute" || d.ConstructorArguments.Count != 2) continue;
                    if (!string.Equals(d.ConstructorArguments[0].Value as string, Key, StringComparison.Ordinal)) continue;
                    string v = d.ConstructorArguments[1].Value as string;
                    if (IsDate(v)) return v;
                }
            }
            catch (Exception) { }
            // Built without the build scripts: the day the file was written.
            try
            {
                string p = a.Location;
                if (!string.IsNullOrEmpty(p) && File.Exists(p)) return File.GetLastWriteTimeUtc(p).ToString(Format, CultureInfo.InvariantCulture);
            }
            catch (Exception) { }
            return "";
        }

        public static bool IsDate(string v)
        {
            DateTime t;
            return !string.IsNullOrEmpty(v) && DateTime.TryParseExact(v, Format, CultureInfo.InvariantCulture, DateTimeStyles.None, out t) && t.Year >= 2026;
        }
    }
}
