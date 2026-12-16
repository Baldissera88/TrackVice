namespace TrackVice.Tests
{
    using System;

    // 3.0.2, package C: Install in the status bar looks at the release again when its files were not attached at the first check.
    public static class V302UpdateTests
    {
        static AppUpdateInfo Release(bool files)
        {
            AppUpdateInfo r = new AppUpdateInfo();
            r.Latest = "3.0.2";
            r.Newer = true;
            r.Url = AppUpdate.ReleasesUrl + "/tag/v3.0.2";
            if (files)
            {
                r.MsiUrl = AppUpdate.ReleasesUrl + "/download/v3.0.2/TrackVice.msi";
                r.ExeUrl = AppUpdate.ReleasesUrl + "/download/v3.0.2/TrackVice.exe";
                r.SumsUrl = AppUpdate.ReleasesUrl + "/download/v3.0.2/SHA256SUMS.txt";
                r.SigUrl = AppUpdate.ReleasesUrl + "/download/v3.0.2/SHA256SUMS.txt.sig";
            }
            return r;
        }

        public static void Run()
        {
            foreach (bool msi in new bool[] { true, false })
            {
                string w = msi ? " (msi)" : " (exe)";
                int calls = 0;
                InstallChoice c = AppUpdate.ResolveForInstall(Release(false), msi, delegate { calls++; return Release(true); });
                T.Check(c.Install && calls == 1 && c.Info.CanInstallWith(msi) && c.Note.Length == 0, "v302 update: no files at first, files now: looks again once and installs" + w);

                calls = 0;
                c = AppUpdate.ResolveForInstall(Release(true), msi, delegate { calls++; return Release(true); });
                T.Check(c.Install && calls == 0, "v302 update: a release with its files is not checked again" + w);

                calls = 0;
                c = AppUpdate.ResolveForInstall(Release(false), msi, delegate { calls++; return Release(false); });
                T.Check(!c.Install && calls == 1, "v302 update: still no files: the release page, after one look" + w);
                T.Eq("The files of 3.0.2 are not attached yet. Try again in a few minutes, or download from the release page.", c.Note, "v302 update: still no files: the note says so" + w);

                AppUpdateInfo old = Release(false);
                AppUpdateInfo bad = new AppUpdateInfo();
                bad.Error = "GitHub could not be reached.";
                c = AppUpdate.ResolveForInstall(old, msi, delegate { return bad; });
                T.Check(!c.Install && object.ReferenceEquals(c.Info, old), "v302 update: a failed look keeps the old answer" + w);
                T.Check(c.Note.Contains("could not be looked at again") && c.Note.Contains("GitHub could not be reached") && !c.Note.Contains(".."), "v302 update: a failed look says so" + w);

                c = AppUpdate.ResolveForInstall(old, msi, delegate { throw new InvalidOperationException("x"); });
                T.Check(!c.Install && object.ReferenceEquals(c.Info, old) && c.Note.Length > 0, "v302 update: a look that throws keeps the old answer" + w);
            }
            T.Check(AppUpdate.ResolveForInstall(null, true, null).Info == null, "v302 update: nothing found gives nothing");
        }
    }
}
