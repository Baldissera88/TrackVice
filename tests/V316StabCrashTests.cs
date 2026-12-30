namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;

    // 3.1.6: an error of the window leaves a small log on the PC, and the next start offers it once.
    public static class V316StabCrashTests
    {
        static Exception Thrown(string message)
        {
            try { Deep(message); }
            catch (Exception ex) { return ex; }
            return null;
        }

        static void Deep(string message)
        {
            try { throw new IOException("The share \\\\files.contoso.com\\trackvice was not reached."); }
            catch (Exception inner) { throw new InvalidOperationException(message, inner); }
        }

        public static void Run()
        {
            string was = ErrorLog.Folder;
            Func<IEnumerable<string>> names = ErrorLog.Names;
            string dir = Path.Combine(Path.GetTempPath(), "tv316-stab-errors-" + Guid.NewGuid().ToString("N"));
            try
            {
                ErrorLog.Folder = dir;
                ErrorLog.Names = delegate { return new string[] { "Contoso", "CONTOSO-PC0417", "anna.hansen" }; };
                T.Eq(null, ErrorLog.PendingCrash(), "no file: nothing to offer");

                DateTime at = new DateTime(2026, 12, 28, 9, 14, 5);
                Exception ex = Thrown("Could not read Contoso from https://contoso.blob.core.windows.net/trackvice?sv=2024-11-04&sig=abcDEF0123456789abcDEF0123456789abcDEF012%3D for anna.hansen@contoso.com on CONTOSO-PC0417, tenant 11111111-1111-4111-8111-111111111111.");
                ErrorLog.Write(ErrorLog.ErrorKind, ex, at, "3.1.6");
                string text = File.ReadAllText(ErrorLog.PathOf);
                T.Check(text.StartsWith("2026-12-28 09:14:05  TrackVice 3.1.6  error: InvalidOperationException: "), "line: the time, the version, the kind and the error: " + text);
                T.Check(text.Contains("V316StabCrashTests.Deep") && text.Contains(" Caused by IOException: "), "line: where it came from, and what caused it");
                T.Check(!text.Contains("abcDEF0123456789") && !text.Contains("sig="), "line: no signature of a link");
                T.Check(!text.Contains("contoso.blob.core.windows.net") && !text.Contains("anna.hansen") && !text.Contains("11111111-1111-4111-8111-111111111111"), "line: no link, no e-mail address and no ID");
                T.Check(text.IndexOf("Contoso", StringComparison.OrdinalIgnoreCase) < 0 && !text.Contains("PC0417"), "line: none of the names TrackVice knows");
                T.Check(text.TrimEnd().IndexOf('\n') < 0, "line: one line for one error");
                T.Check(!text.Contains(Path.GetTempPath().TrimEnd(Path.DirectorySeparatorChar)) && !text.Contains(".cs:"), "line: no file paths of the stack");
                T.Eq(null, ErrorLog.PendingCrash(), "an error TrackVice went on from is not offered at the next start");

                // An unexpected end: the next start offers it once.
                ErrorLog.Write(ErrorLog.CrashKind, Thrown("The list has no row 7."), at.AddMinutes(1), "3.1.6");
                string crash = ErrorLog.PendingCrash();
                T.Check(crash != null && crash.StartsWith("2026-12-28 09:15:05  TrackVice 3.1.6  crash: InvalidOperationException: The list has no row 7."), "crash: the next start finds it: " + crash);
                string offer = ErrorLog.OfferText(crash);
                T.Check(offer.StartsWith("TrackVice ended unexpectedly the last time (2026-12-28 09:15:05).") && offer.Contains(ErrorLog.PathOf) && offer.Contains("nothing was sent"), "crash: the offer says when, where the file is, and that nothing was sent");
                ErrorLog.MarkOffered(crash);
                T.Eq(null, ErrorLog.PendingCrash(), "crash: offered once, not at every start");
                ErrorLog.Write(ErrorLog.CrashKind, Thrown("Another one."), at.AddMinutes(9), "3.1.6");
                T.Check(ErrorLog.PendingCrash() != null && ErrorLog.PendingCrash().Contains("Another one."), "crash: a new one is offered again");
                T.Check(ErrorLog.BoxNote().Contains(ErrorLog.PathOf), "crash: the box of the error names the file");

                // The file stays small.
                Exception big = new InvalidOperationException(new string('x', 2000));
                for (int i = 0; i < 400; i++) ErrorLog.Write(ErrorLog.ErrorKind, big, at.AddHours(1).AddSeconds(i), "3.1.6");
                long size = new FileInfo(ErrorLog.PathOf).Length;
                T.Check(size <= ErrorLog.MaxBytes + 4096, "size: the file stays at about 256 KB (" + size + ")");
                string[] lines = File.ReadAllLines(ErrorLog.PathOf);
                T.Check(lines[lines.Length - 1].StartsWith(at.AddHours(1).AddSeconds(399).ToString("yyyy-MM-dd HH:mm:ss")), "size: the newest lines are the ones kept");

                // A folder that cannot be written does not turn an error into a second one.
                ErrorLog.Folder = Path.Combine(ErrorLog.PathOf, "not a folder");
                ErrorLog.Write(ErrorLog.CrashKind, big, at, "3.1.6");
                T.Eq(null, ErrorLog.PendingCrash(), "no folder: writing and reading fail quietly");
                T.Check(ErrorLog.Describe(null) == "Unknown error", "no error: says so");

                // A wall screen starts again once.
                T.Check(ErrorLog.ShouldRestart(new string[] { "--wall" }) && ErrorLog.ShouldRestart(new string[] { "--customer", "Contoso", "--WALL" }), "wall: starts again after an unexpected end");
                T.Check(!ErrorLog.ShouldRestart(new string[] { "--wall", ErrorLog.AfterCrashArg }), "wall: not a second time in a row");
                T.Check(!ErrorLog.ShouldRestart(new string[0]) && !ErrorLog.ShouldRestart(null) && !ErrorLog.ShouldRestart(new string[] { "--wall", "--shot", "a.png" }), "wall: a normal window and a picture do not start again");
                T.Eq("\"--wall\" \"--customer\" \"Contoso Ltd\" --after-crash", ErrorLog.RestartArgs(new string[] { "--wall", "--customer", "Contoso Ltd" }), "wall: the same arguments, quoted, and the mark");

                string program = File.ReadAllText(Path.Combine("src", "Program.cs")), safe = File.ReadAllText(Path.Combine("src", "Ui.Controls.cs"));
                T.Check(program.Contains("ErrorLog.Write(ErrorLog.CrashKind, ex, DateTime.Now, Version);") && program.Contains("LaunchGuard.Details(ex) + ErrorLog.BoxNote()"), "wiring: an error nothing caught is written, and its box names the file");
                T.Check(program.Contains("string crashed = o.Shot == null && o.Demo == null ? ErrorLog.PendingCrash() : null;") && program.Contains("ErrorLog.MarkOffered(crashed);"), "wiring: the next start offers it once, not in a picture or a demo");
                T.Check(safe.Contains("if (ex != null) ErrorLog.Write(ErrorLog.ErrorKind, ex, DateTime.Now, Program.Version);"), "wiring: errors the window reports are written too");
            }
            finally
            {
                ErrorLog.Folder = was;
                ErrorLog.Names = names;
                try { Directory.Delete(dir, true); } catch (Exception) { }
            }
        }
    }
}
