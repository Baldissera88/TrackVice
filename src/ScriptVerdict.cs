namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Text;
    using System.Text.RegularExpressions;

    // Platform script and remediation rules (S1-S7, R1-R2). Pure: decides from the attempts, events and Info of the item.
    public static class ScriptVerdict
    {
        // What the compact IME fail details say (Info "IME fail details").
        sealed class Fail
        {
            public long? ErrorCode;
            public string Signing, Encryption, Message;
        }

        public const string NoErrorWhy = "Usually the IME stopped it (time limit of 30 min), the signature check failed, or the script ran as the user without the rights it needs.";
        public const string RunAsSystemWords = "The IME ran the user's copy as System (\"The policy needs be run as System\").";

        public static Verdict Of(Session s, Item i, DateTime nowUtc)
        {
            if (i == null) return null;
            if (i.Kind == RemediationKeys.Kind) return Remediation(i);
            if (i.Kind != Kinds.Script) return null;
            Attempt last = i.Current;
            Attempt earlier = null;
            if (last != null)
                for (int k = i.Attempts.Count - 2; k >= 0; k--)
                    if (i.Attempts[k].State == State.Succeeded) { earlier = i.Attempts[k]; break; }

            // S7: the agent's own script in a session from the agent.
            if (ScriptRerun.IsAgentRerun(s, i)) return AgentScript(i, last, earlier);

            if (last == null) return RegistryOnly(i);
            if (last.State != State.Failed) return null;

            string error = AttemptError(i, last);
            Fail f = OfAttempt(i, last, FailEvent) ? Details(i) : null;
            bool exitZero = !last.ExitCode.HasValue || last.ExitCode.Value == 0;
            bool imeCode = f != null && f.ErrorCode.HasValue && f.ErrorCode.Value != 0;
            bool runAsSystem = i.Get(InfoKeys.ImeRunAsSystem) != null && OfAttempt(i, last, SystemEvent);

            // S5: the IME did not run it.
            if (f != null && (f.Signing != null || f.Encryption != null))
            {
                Verdict v = Failed(VerdictCodes.FailedClear, last, true);
                string what = f.Signing != null ? "the signature check failed (" + f.Signing + ")" : "the script could not be decrypted (" + f.Encryption + ")";
                v.What = "The IME did not run it: " + what + ".";
                v.Why = runAsSystem ? RunAsSystemWords : null;
                v.Todo = f.Signing != null ? "Sign the script with a certificate the device trusts, or set Enforce script signature check to No." : "Run the sync again. If it keeps failing, assign the script again.";
                return v;
            }

            // S3: a real failure.
            if (!exitZero || error != null || imeCode)
            {
                Verdict v = Failed(VerdictCodes.FailedClear, last, true);
                string at = Txt.LocalTime(last.EndUtc ?? last.StartUtc);
                string code = !exitZero ? " with exit code " + Errors.Short(last.ExitCode) : imeCode ? " with IME error code " + Errors.Short(f.ErrorCode) : "";
                v.What = "It failed at " + at + Who(last, " for ") + code + (error != null ? ": \"" + Txt.Short(error, 300) + "\"" : "") + ".";
                if (earlier != null) v.What += " It had succeeded at " + Txt.LocalTime(earlier.EndUtc ?? earlier.StartUtc) + Who(earlier, " for ") + ".";
                v.Why = runAsSystem ? RunAsSystemWords : null;
                v.Todo = Hint(i, error);
                return v;
            }

            // S1: ran before, ran again, reported as failed with nothing behind it.
            if (earlier != null)
            {
                Verdict v = new Verdict();
                v.Code = VerdictCodes.DoneWithNote;
                v.State = State.Succeeded;
                v.Chip = "Done";
                v.Sub = "finished: success · note";
                v.Level = WatchHead.Good;
                v.What = RerunWhat(earlier, last);
                bool users = last.Context == "User" || runAsSystem;
                v.Why = users ? "The script is also assigned to a user group, so the IME runs it again when a user signs in." + (runAsSystem ? " " + RunAsSystemWords : "") : null;
                v.Todo = users ? "Nothing is needed on this device. To stop the extra run, assign the script to device groups only." : "Nothing is needed on this device. If it keeps happening, look at the IME log lines around " + Txt.LocalTime(last.EndUtc ?? last.StartUtc) + ".";
                return v;
            }

            // S4: failed, exit code 0, no error, nothing earlier.
            if (last.ExitCode.HasValue)
            {
                Verdict v = Failed(VerdictCodes.ReportedFailedNoError, last, false);
                v.Chip = "Failed";
                v.What = "Intune reported the script as failed, but PowerShell exited with 0 and the script wrote no error text.";
                v.Why = NoErrorWhy + (runAsSystem ? " " + RunAsSystemWords : "");
                v.Todo = "Look at the IME log lines of this run (Show log lines). If it should run as System, set Run this script using the logged on credentials to No.";
                return v;
            }
            return null;
        }

        static Verdict Failed(string code, Attempt last, bool withCode)
        {
            Verdict v = new Verdict();
            v.Code = code;
            v.State = State.Failed;
            v.Level = WatchHead.Bad;
            v.Attention = true;
            v.Chip = withCode && last.ExitCode.HasValue && last.ExitCode.Value != 0 ? "Failed · " + Errors.Short(last.ExitCode) : "Failed";
            v.Sub = "finished: failed";
            return v;
        }

        static string RerunWhat(Attempt earlier, Attempt last)
        {
            string exit = last.ExitCode.HasValue ? "PowerShell exited with 0 and the script wrote no error." : "PowerShell gave no error text and no failing exit code.";
            return "It ran at " + Txt.LocalTime(earlier.StartUtc) + Who(earlier, " for ") + " and succeeded at " + Txt.LocalTime(earlier.EndUtc ?? earlier.StartUtc)
                + ". At " + Txt.LocalTime(last.StartUtc) + " it ran again" + Who(last, " for ") + "; the Intune Management Extension reported that run as failed at "
                + Txt.LocalTime(last.EndUtc ?? last.StartUtc) + ", but " + exit;
        }

        // S7: the agent's script is done, whatever its later run said. The finding of ScriptRerun.Add carries the words.
        static Verdict AgentScript(Item i, Attempt last, Attempt earlier)
        {
            Verdict v = new Verdict();
            v.Code = VerdictCodes.DoneWithNote;
            v.State = State.Succeeded;
            v.Chip = "Done";
            v.Sub = "finished: success · note";
            v.Level = WatchHead.Good;
            string reason = ScriptRerun.Reason(i, last);
            v.What = "The agent is installed and running (this session comes from it). A later run of its script failed: " + (string.IsNullOrEmpty(reason) ? "no error text was seen" : Txt.Short(reason, 200)) + ".";
            v.Why = "Usually a short network outage, or the script also runs for the user." + (ScriptRerun.IsNetworkError(reason) ? " " + ScriptRerun.NetworkWords : "");
            v.Todo = "Nothing is needed on this device.";
            return v;
        }

        // S2: no log attempts (the log rolled over); the registry has the results of both contexts.
        static Verdict RegistryOnly(Item i)
        {
            ScriptResult dev = ScriptResult.Parse(i.Get(InfoKeys.ScriptResultAsDevice));
            ScriptResult usr = ScriptResult.Parse(i.Get(InfoKeys.ScriptResultAsUser));
            if (dev == null || usr == null || !dev.Success || usr.Success || usr.ErrorCode.HasValue && usr.ErrorCode.Value != 0) return null;
            Verdict v = new Verdict();
            v.Code = VerdictCodes.DoneWithNote;
            v.State = State.Succeeded;
            v.Chip = "Done";
            v.Sub = "finished: success · note";
            v.Level = WatchHead.Good;
            v.What = "It succeeded for the device" + At(dev.TimeUtc) + ". The run for the user" + At(usr.TimeUtc) + " was reported as failed with error code 0.";
            v.Why = "The script is also assigned to a user group, so the IME runs it again when a user signs in.";
            v.Todo = "Nothing is needed on this device. To stop the extra run, assign the script to device groups only.";
            return v;
        }

        static string At(DateTime? t)
        {
            return t.HasValue ? " at " + Txt.LocalTime(t.Value) : "";
        }

        static string Who(Attempt a, string lead)
        {
            return a.Context == "User" ? lead + "the user" : a.Context == "Device" ? lead + "the device" : "";
        }

        static string Hint(Item i, string error)
        {
            if (Why.LikelyBitnessMismatch(i.Get("PowerShell host"), error))
                return "Set \"Run script in 64 bit PowerShell Host\" to Yes in the script's settings, or start the 64-bit host from the script through %windir%\\SysNative.";
            return Explain.Hint(i);
        }

        // ---------- remediations ----------

        static Verdict Remediation(Item i)
        {
            RemediationResult dev = RemediationResult.Parse(i.Get(InfoKeys.RemediationResultAsDevice));
            RemediationResult usr = RemediationResult.Parse(i.Get(InfoKeys.RemediationResultAsUser));
            if (dev == null || usr == null) return null;
            RemediationResult ok = !dev.Failed ? dev : !usr.Failed ? usr : null;
            RemediationResult bad = dev.Failed && !usr.Failed ? dev : usr.Failed && !dev.Failed ? usr : null;
            if (ok == null || bad == null) return null;
            if (ok.TimeUtc.HasValue && bad.TimeUtc.HasValue && bad.TimeUtc.Value < ok.TimeUtc.Value) return null;
            string okWho = ok == dev ? "device" : "user", badWho = bad == dev ? "device" : "user";
            Verdict v = new Verdict();
            if (bad.ErrorCode == 0 && !bad.ScriptError)
            {
                v.Code = VerdictCodes.DoneWithNote;
                v.State = State.Succeeded;
                v.Chip = "Done";
                v.Sub = "finished: success · note";
                v.Level = WatchHead.Good;
                v.What = "It ran for the " + okWho + At(ok.TimeUtc) + " with result " + ok.Status + ". The run for the " + badWho + At(bad.TimeUtc) + " was reported as failed without an error code.";
                v.Todo = "Nothing is needed on this device. If the remediation should run once per device, assign it to device groups.";
                return v;
            }
            // R2: the later run failed for a reason.
            v.Code = VerdictCodes.FailedClear;
            v.State = State.Failed;
            v.Chip = "Failed";
            v.Sub = "finished: failed";
            v.Level = WatchHead.Bad;
            v.Attention = true;
            v.What = "The run for the " + badWho + At(bad.TimeUtc) + " failed" + (bad.ErrorCode != 0 ? " with error " + Errors.Short(bad.ErrorCode) : "") + (bad.ScriptError ? " and the script wrote an error" : "")
                + ". The run for the " + okWho + At(ok.TimeUtc) + " had finished with result " + ok.Status + ".";
            v.Todo = "Open the remediation in Intune and look at the device status for each context.";
            return v;
        }

        // ---------- errors of one attempt ----------

        // The error text of one attempt: the newest "Script error:" event between its start and the start of the next attempt.
        // Warnings are events of their own ("Script warning:") and do not count.
        public static string AttemptError(Item i, Attempt a)
        {
            if (i == null) return null;
            if (a == null) return LastError(i, DateTime.MinValue, DateTime.MaxValue);
            DateTime from = a.StartUtc, to = DateTime.MaxValue;
            int at = i.Attempts.IndexOf(a);
            if (at >= 0 && at + 1 < i.Attempts.Count) to = i.Attempts[at + 1].StartUtc;
            return LastError(i, from, to);
        }

        static string LastError(Item i, DateTime from, DateTime to)
        {
            string best = null;
            DateTime bestT = DateTime.MinValue;
            foreach (TEvent e in i.Events)
            {
                if (e.Text == null || !e.Text.StartsWith("Script error:", StringComparison.Ordinal)) continue;
                if (e.TimeUtc < from || e.TimeUtc >= to) continue;
                if (best == null || e.TimeUtc >= bestT) { best = e.Text.Substring(13).Trim(); bestT = e.TimeUtc; }
            }
            return string.IsNullOrEmpty(best) ? null : best;
        }

        // ---------- IME fail details ----------

        // The events the reader writes with the Info "IME fail details" and "IME run as System".
        public const string FailEvent = "IME: run reported failed";
        public const string SystemEvent = "IME: the policy needs be run as System";

        // The Info of the item is the newest the IME said, whatever run it was about. It counts for this attempt when its event
        // falls in the attempt, or when the item has no such event at all (nothing to tell the runs apart by).
        static bool OfAttempt(Item i, Attempt a, string eventText)
        {
            bool any = false;
            DateTime from = a.StartUtc, to = DateTime.MaxValue;
            int at = i.Attempts.IndexOf(a);
            if (at >= 0 && at + 1 < i.Attempts.Count) to = i.Attempts[at + 1].StartUtc;
            foreach (TEvent e in i.Events)
            {
                if (e.Text == null || !e.Text.StartsWith(eventText, StringComparison.Ordinal)) continue;
                any = true;
                if (e.TimeUtc >= from && e.TimeUtc < to) return true;
            }
            return !any;
        }

        static Fail Details(Item i)
        {
            string text = i.Get(InfoKeys.ImeFailDetails);
            if (string.IsNullOrEmpty(text)) return null;
            Fail f = new Fail();
            foreach (string raw in text.Split(new string[] { ", " }, StringSplitOptions.RemoveEmptyEntries))
            {
                string p = raw.Trim();
                long n;
                if (p.StartsWith("ErrorCode ", StringComparison.Ordinal) && long.TryParse(p.Substring(10), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out n)) f.ErrorCode = n;
                else if (p.StartsWith("signing failed", StringComparison.Ordinal)) f.Signing = After(p);
                else if (p.StartsWith("encryption failed", StringComparison.Ordinal)) f.Encryption = After(p);
                else if (p.StartsWith("message: ", StringComparison.Ordinal)) f.Message = p.Substring(9);
            }
            return f;
        }

        // "signing failed: (Failure)" and the older "signing failed (Failure)" both give "(Failure)".
        static string After(string p)
        {
            int c = p.IndexOf(": ", StringComparison.Ordinal);
            if (c >= 0) return p.Substring(c + 2);
            int sp = p.IndexOf(' ', p.IndexOf(' ') + 1);
            string rest = sp < 0 ? "" : p.Substring(sp + 1).Trim();
            return rest.Length > 0 ? rest : "no message";
        }
    }

    // The compact details of "[PowerShell] Fail, the details are {...}", for Info "IME fail details".
    // "ErrorCode 0, signing ok", "ErrorCode 5, signing failed: (Failure), encryption failed: (Failure), message: text". Works on cut JSON too.
    public static class ImeFailDetails
    {
        static readonly Regex RxField = new Regex("\"(?<k>[A-Za-z]+)\"\\s*:\\s*(?:\"(?<s>(?:[^\"\\\\]|\\\\.)*)\"|(?<n>-?\\d+))", RegexOptions.Compiled);

        static bool Ok(string v)
        {
            if (string.IsNullOrEmpty(v)) return true;
            string t = v.Trim().Trim('(', ')');
            return t.Length == 0 || t.Equals("Success", StringComparison.OrdinalIgnoreCase);
        }

        static string Clean(string v)
        {
            return Txt.Short((v ?? "").Replace("\\\"", "\"").Replace("\\\\", "\\").Replace(", ", "; ").Trim(), 120);
        }

        public static string Parse(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            string code = null, sign = null, enc = null, msg = null;
            bool seenSign = false, seenEnc = false;
            foreach (Match m in RxField.Matches(json))
            {
                string k = m.Groups["k"].Value;
                string v = m.Groups["s"].Success ? m.Groups["s"].Value : m.Groups["n"].Value;
                switch (k)
                {
                    case "ErrorCode": if (m.Groups["n"].Success) code = v; break;
                    case "SigningMsg": seenSign = true; sign = v; break;
                    case "EncryptionMsg": seenEnc = true; enc = v; break;
                    case "ExecutionMsg":
                    case "ErrorMsg": if (!Ok(v) && msg == null) msg = v; break;
                }
            }
            List<string> l = new List<string>();
            if (code != null) l.Add("ErrorCode " + code);
            if (seenSign) l.Add(Ok(sign) ? "signing ok" : "signing failed: " + Clean(sign));
            if (seenEnc && !Ok(enc)) l.Add("encryption failed: " + Clean(enc));
            if (msg != null) l.Add("message: " + Clean(msg));
            if (l.Count == 0) return null;
            return Txt.Short(string.Join(", ", l.ToArray()), 300);
        }
    }

    // "Success, 0, 2026-12-15T22:00:03Z": the result of a platform script for the device or the user (Info "Script result as ...").
    public sealed class ScriptResult
    {
        public bool Success;
        public long? ErrorCode;
        public DateTime? TimeUtc;

        public static ScriptResult Parse(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            string[] p = text.Split(new char[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            if (p.Length == 0) return null;
            ScriptResult r = new ScriptResult();
            string first = p[0].Trim();
            if (first.Equals("Success", StringComparison.OrdinalIgnoreCase)) r.Success = true;
            else if (!first.Equals("Failed", StringComparison.OrdinalIgnoreCase)) return null;
            for (int k = 1; k < p.Length; k++)
            {
                string t = p[k].Trim();
                DateTime d;
                // The reader writes "ErrorCode 5"; a plain number is read too.
                if (t.StartsWith("ErrorCode", StringComparison.OrdinalIgnoreCase)) t = t.Substring(9).Trim(' ', '=', ':');
                if (DateTime.TryParse(t, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out d) && t.IndexOf('-') > 0) r.TimeUtc = d;
                else if (!r.ErrorCode.HasValue) r.ErrorCode = Errors.Parse(t);
            }
            return r;
        }
    }

    // "No issue|0|2026-12-16T08:10:00Z|ok": what a remediation said for the device or for the user (Info "Remediation result as ...").
    public sealed class RemediationResult
    {
        public string Status;
        public long ErrorCode;
        public DateTime? TimeUtc;
        public bool Failed, ScriptError;

        public static string Format(string status, long errorCode, DateTime? timeUtc, bool failed, bool scriptError)
        {
            return (status ?? "").Replace('|', ' ') + "|" + errorCode.ToString(CultureInfo.InvariantCulture) + "|"
                + (timeUtc.HasValue ? timeUtc.Value.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture) : "") + "|" + (failed ? "failed" : "ok") + (scriptError ? "|script error" : "");
        }

        public static RemediationResult Parse(string text)
        {
            if (string.IsNullOrEmpty(text)) return null;
            string[] p = text.Split('|');
            if (p.Length < 4) return null;
            RemediationResult r = new RemediationResult();
            r.Status = p[0];
            long n;
            if (long.TryParse(p[1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out n)) r.ErrorCode = n;
            DateTime d;
            if (DateTime.TryParse(p[2], CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out d)) r.TimeUtc = d;
            r.Failed = p[3] == "failed";
            r.ScriptError = p.Length > 4 && p[4] == "script error";
            return r;
        }
    }
}
