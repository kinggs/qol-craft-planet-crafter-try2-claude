namespace QolCraft.Logic
{
    /// <summary>Composes the auto-stamped display version: <c>&lt;semver&gt;+b&lt;count&gt;.&lt;sha&gt;</c>.</summary>
    public static class BuildInfo
    {
        public static string Compose(string semVer, string buildStamp)
        {
            if (string.IsNullOrWhiteSpace(semVer))
            {
                semVer = "0.0.0";
            }
            return string.IsNullOrWhiteSpace(buildStamp) ? semVer.Trim() : semVer.Trim() + "+" + buildStamp.Trim();
        }
    }
}
