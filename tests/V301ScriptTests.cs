namespace TrackVice.Tests
{
    using System;
    using System.Collections.Generic;

    // 3.0.1: platform scripts and remediations that report differently than they ran (S1-S7, R1-R2). Made-up data.
    public static class V301ScriptTests
    {
        static readonly DateTime T0 = V301Data.T0;

        // A session with the items in the phases of their keys. Their events are put in the session too.
        internal static Session Sess(string mode, params Item[] items)
        {
            Session s = new Session();
            s.Mode = mode;
            foreach (Item i in items)
            {
                Phase p = s.FindPhase(i.PhaseKey);
                if (p == null)
                {
                    p = new Phase();
                    p.Key = i.PhaseKey;
                    p.Name = Phases.Name(i.PhaseKey);
                    p.Order = Phases.Order(i.PhaseKey);
                    s.Phases.Add(p);
                    s.Index(p);
                }
                s.Items.Add(i);
                s.Index(i);
                p.Items.Add(i);
                foreach (TEvent e in i.Events) s.Events.Add(e);
            }
            return s;
        }

        internal static TEvent Ev(Item i, double sec, string text, int severity)
        {
            TEvent e = new TEvent();
            e.TimeUtc = T0.AddSeconds(sec);
            e.Source = "AgentExecutor";
            e.Severity = severity;
            e.Text = text;
            e.ItemKey = i.Key;
            i.Events.Add(e);
            return e;
        }

        static object[] A(double start, double len, State st, object exit, string ctx)
        {
            return new object[] { start, len, st, exit, ctx };
        }

        static string Lt(double sec)
        {
            return Txt.LocalTime(T0.AddSeconds(sec));
        }

        static Finding Find(Session s, string kind)
        {
            foreach (Finding f in s.Findings) if (f.Kind == kind) return f;
            return null;
        }

        static string AllText(Session s, Item i)
        {
            string t = "";
            if (i.Verdict != null) t += i.Verdict.What + "|" + i.Verdict.Why + "|" + i.Verdict.Todo + "|";
            foreach (Finding f in s.Findings) t += f.Title + "|" + f.Message + "|" + f.Hint + "|";
            return t;
        }

        static string Fingerprint(Session s)
        {
            string t = "";
            foreach (Item i in s.Items) t += i.Key + ":" + i.State + ":" + i.Percent + ":" + i.ExitCode + ":" + (i.Verdict != null ? i.Verdict.Code : "-") + ";";
            foreach (Finding f in s.Findings) t += f.Kind + ":" + f.Severity + ":" + f.ItemKey + ":" + f.Message + ";";
            return t;
        }

        static Item Rerun(string name)
        {
            return V301Data.Script(name, A(0, 3, State.Succeeded, 0, "Device"), A(310, 9, State.Failed, null, "User"));
        }

        public static void Run()
        {
            Harmless();
            Real();
            OldError();
            OnlyFailedExit0();
            Signing();
            RegistryOnly();
            RunAsSystem();
            Details();
            AgentScript();
            Idempotent();
            Remediations();
        }

        // S1
        static void Harmless()
        {
            Item it = Rerun("Modern Workplace - Client Setup");
            V301Data.Info(it, "PowerShell host", "64-bit");
            Session s = Sess(Modes.Intune, it);
            Finder.Run(s, T0.AddMinutes(30), false);
            T.Eq(State.Succeeded, it.State, "S1: a harmless later report does not fail the script");
            T.Check(it.Verdict != null && it.Verdict.Code == VerdictCodes.DoneWithNote, "S1: done with a note");
            T.Eq("Done", it.Verdict != null ? it.Verdict.Chip : null, "S1: the chip says Done");
            T.Eq(100, it.Percent ?? -1, "S1: a done item shows 100");
            T.Eq(0, s.FindPhase(Phases.Scripts).FailedCount, "S1: the phase has no failed item");
            OverviewDevice d = new OverviewDevice();
            d.S = s;
            d.D = new RemoteDeployment();
            T.Check(!d.HasFailed, "S1: the device is not failed");
            int attention = 0;
            foreach (Finding f in s.Findings) if (OverviewModel.WorthActing(f)) attention++;
            T.Eq(0, attention, "S1: nothing needs attention");
            string what = it.Verdict.What;
            T.Check(what.Contains(Lt(3)) && what.Contains(Lt(319)), "S1: the words give both times");
            T.Check(what.Contains("no error text and no failing exit code"), "S1: and what PowerShell did");
            T.Check(Rerun("x").Verdict == null, "an item that was not run through the reconciler has no verdict");
            T.Check(!AllText(s, it).Contains("failed with exit code 0"), "S1: no text says failed with exit code 0");
            T.Check(it.Verdict.Why.Contains("assigned to a user group"), "S1: why it ran again");
            Finding r = Find(s, FindingKinds.Reconciled);
            T.Check(r != null && r.Severity == 0 && r.ItemKey == it.Key, "S1: one finding, severity 0");
            T.Check(Find(s, FindingKinds.Failed) == null, "S1: no Failed finding");
            Finding u = Find(s, FindingKinds.ScriptUsers);
            T.Check(u != null && u.Severity == 0, "S1: the finding about users is only information");
            T.Check(u != null && !u.Message.Contains("failed when it ran again"), "S1: and does not say failed");

            // A rerun for the device: no users sentence.
            Item dev = V301Data.Script("Set time zone", A(0, 3, State.Succeeded, 0, "Device"), A(310, 9, State.Failed, 0, "Device"));
            Session sd = Sess(Modes.Intune, dev);
            Finder.Run(sd, T0.AddMinutes(30), false);
            T.Check(dev.Verdict != null && dev.Verdict.Code == VerdictCodes.DoneWithNote && dev.Verdict.Why == null, "S1: a device rerun has no users sentence");
            T.Check(dev.Verdict.What.Contains("PowerShell exited with 0 and the script wrote no error"), "S1: exit code 0 in plain words");

            // A longer first run, a third failed one: still S1 when an earlier one succeeded.
            Item three = V301Data.Script("Three", A(0, 3, State.Succeeded, 0, "Device"), A(100, 9, State.Failed, 1, "Device"), A(400, 9, State.Failed, null, "Device"));
            Session s3 = Sess(Modes.Intune, three);
            Finder.Run(s3, T0.AddMinutes(30), false);
            T.Check(three.Verdict != null && three.Verdict.Code == VerdictCodes.DoneWithNote, "S1: judged on the last attempt only");
        }

        // S3
        static void Real()
        {
            Item it = V301Data.Script("Set time zone", A(0, 3, State.Succeeded, 0, "Device"), A(310, 9, State.Failed, 1, "User"));
            Ev(it, 312, "Script error: Access is denied.", 2);
            V301Data.Info(it, "PowerShell exit code", "1");
            Session s = Sess(Modes.Intune, it);
            Finder.Run(s, T0.AddMinutes(30), false);
            T.Eq(State.Failed, it.State, "S3: a real failure stays failed");
            T.Check(it.Verdict != null && it.Verdict.Code == VerdictCodes.FailedClear, "S3: failed clear");
            T.Eq("Failed · 1", it.Verdict.Chip, "S3: the chip has the code");
            T.Check(it.Verdict.What.Contains("exit code 1") && it.Verdict.What.Contains("Access is denied"), "S3: exit code and error");
            T.Check(it.Verdict.What.Contains("It had succeeded at " + Lt(3) + " for the device"), "S3: and the earlier success");
            Finding f = Find(s, FindingKinds.Failed);
            T.Check(f != null && f.Message.Contains("exit code 1") && f.Message.Contains("Access is denied"), "S3: the Failed finding stays");
            T.Check(Find(s, FindingKinds.Reconciled) == null, "S3: no Reconciled finding for a failure");

            // Error text with exit code 0: also a failure.
            Item e0 = V301Data.Script("Set time zone", A(0, 3, State.Succeeded, 0, "Device"), A(310, 9, State.Failed, 0, "Device"));
            Ev(e0, 312, "Script error: Cannot find path", 2);
            Finder.Run(Sess(Modes.Intune, e0), T0.AddMinutes(30), false);
            T.Check(e0.Verdict != null && e0.Verdict.Code == VerdictCodes.FailedClear && e0.State == State.Failed, "S3: an error text fails a run with exit code 0");
            T.Check(!e0.Verdict.What.Contains("exit code 0"), "S3: without the words exit code 0");

            // Warnings only: no error.
            Item w = Rerun("Warn");
            Ev(w, 312, "Script warning: WARNING: module is old", 1);
            Finder.Run(Sess(Modes.Intune, w), T0.AddMinutes(30), false);
            T.Check(w.Verdict != null && w.Verdict.Code == VerdictCodes.DoneWithNote, "S1: warnings count as no error");

            // An IME error code other than 0 is a real failure.
            Item c = Rerun("Code");
            V301Data.Info(c, InfoKeys.ImeFailDetails, "ErrorCode 5, signing ok");
            Finder.Run(Sess(Modes.Intune, c), T0.AddMinutes(30), false);
            T.Check(c.Verdict != null && c.Verdict.Code == VerdictCodes.FailedClear && c.State == State.Failed, "S3: an IME error code is a failure");
        }

        // The error of an earlier run is not blamed on the later one.
        static void OldError()
        {
            Item it = V301Data.Script("Old", A(0, 3, State.Failed, 1, "Device"), A(310, 9, State.Failed, 0, "Device"));
            Ev(it, 2, "Script error: The old error", 2);
            T.Eq("The old error", ScriptVerdict.AttemptError(it, it.Attempts[0]), "the error belongs to attempt 1");
            T.Check(ScriptVerdict.AttemptError(it, it.Attempts[1]) == null, "attempt 2 has none");
            T.Check(Explain.ScriptError(it) == null, "Explain.ScriptError is of the newest attempt");
            Session s = Sess(Modes.Intune, it);
            Finder.Run(s, T0.AddMinutes(30), false);
            T.Check(it.Verdict != null && it.Verdict.Code == VerdictCodes.ReportedFailedNoError, "an old error does not make the later run a failure with a text");
            T.Check(!AllText(s, it).Contains("The old error"), "the old error is in none of the words");

            Item ok = V301Data.Script("Old2", A(0, 3, State.Succeeded, 0, "Device"), A(310, 9, State.Failed, 0, "Device"));
            Ev(ok, 2, "Script error: The old error", 2);
            Session so = Sess(Modes.Intune, ok);
            Finder.Run(so, T0.AddMinutes(30), false);
            T.Check(ok.Verdict != null && ok.Verdict.Code == VerdictCodes.DoneWithNote, "S1: the error of the first run is not used for the second");
            T.Eq("The old error", ScriptVerdict.AttemptError(ok, null), "without an attempt the newest error is found");
        }

        // S4
        static void OnlyFailedExit0()
        {
            Item it = V301Data.Script("Client setup", A(0, 9, State.Failed, 0, "Device"));
            V301Data.Info(it, "PowerShell exit code", "0");
            V301Data.Info(it, "PowerShell host", "64-bit");
            Session s = Sess(Modes.Intune, it);
            Finder.Run(s, T0.AddMinutes(30), false);
            T.Eq(State.Failed, it.State, "S4: stays failed");
            T.Check(it.Verdict != null && it.Verdict.Code == VerdictCodes.ReportedFailedNoError, "S4: reported failed, no error");
            T.Eq("Failed", it.Verdict.Chip, "S4: the chip says Failed");
            T.Check(it.Verdict.What.Contains("PowerShell exited with 0"), "S4: says what PowerShell did");
            T.Check(it.Verdict.Why.Contains("time limit of 30 min"), "S4: and the usual reasons");
            Finding f = Find(s, FindingKinds.Failed);
            T.Check(f != null && f.Message.Contains("PowerShell exited with 0") && f.Message.Contains("64-bit"), "S4: the Failed finding says it in plain words");
            T.Check(!AllText(s, it).Contains("exit code 0"), "S4: never failed with exit code 0");
            T.Check(f != null && f.Hint != null && f.Hint.Contains("Run this script using the logged on credentials"), "S4: the hint");

            // Without a verdict (an exit code only in Info): the old text no longer says exit code 0.
            Item bare = V301Data.Script("Bare", A(0, 9, State.Failed, null, "Device"));
            V301Data.Info(bare, "PowerShell exit code", "0");
            Session sb = Sess(Modes.Intune, bare);
            Finder.Run(sb, T0.AddMinutes(30), false);
            Finding fb = Find(sb, FindingKinds.Failed);
            T.Check(fb != null && !fb.Message.Contains("exit code 0"), "the Failed finding never says exit code 0");
        }

        // S5
        static void Signing()
        {
            Item it = V301Data.Script("Unsigned", A(0, 3, State.Succeeded, 0, "Device"), A(310, 9, State.Failed, null, "Device"));
            V301Data.Info(it, InfoKeys.ImeFailDetails, "ErrorCode 0, signing failed: (Failure)");
            Session s = Sess(Modes.Intune, it);
            Finder.Run(s, T0.AddMinutes(30), false);
            T.Eq(State.Failed, it.State, "S5: a signature failure is a failure");
            T.Check(it.Verdict != null && it.Verdict.What.Contains("signature check failed") && it.Verdict.What.Contains("(Failure)"), "S5: the words");
            T.Check(it.Verdict.Todo.Contains("Enforce script signature check"), "S5: what to do");
            Finding f = Find(s, FindingKinds.Failed);
            T.Check(f != null && f.Message.Contains("The IME did not run it"), "S5: the Failed finding says it");

            Item ok = Rerun("Signed");
            V301Data.Info(ok, InfoKeys.ImeFailDetails, "ErrorCode 0, signing ok");
            Finder.Run(Sess(Modes.Intune, ok), T0.AddMinutes(30), false);
            T.Check(ok.Verdict != null && ok.Verdict.Code == VerdictCodes.DoneWithNote, "S1: a good signature and error code 0 do not stop it");
        }

        // S2
        static void RegistryOnly()
        {
            Item it = V301Data.Script("Registry only");
            it.State = State.Failed;
            V301Data.Info(it, InfoKeys.ScriptResultAsDevice, "Success, 0, 2026-12-15T22:00:03Z");
            V301Data.Info(it, InfoKeys.ScriptResultAsUser, "Failed, 0, 2026-12-15T22:05:19Z");
            Session s = Sess(Modes.Intune, it);
            Finder.Run(s, T0.AddMinutes(30), false);
            T.Eq(State.Succeeded, it.State, "S2: device success, user failed with 0: done");
            T.Check(it.Verdict != null && it.Verdict.Code == VerdictCodes.DoneWithNote, "S2: done with a note");
            T.Check(it.Verdict.What.Contains(Txt.LocalTime(new DateTime(2026, 12, 15, 22, 0, 3, DateTimeKind.Utc))) && it.Verdict.What.Contains(Txt.LocalTime(new DateTime(2026, 12, 15, 22, 5, 19, DateTimeKind.Utc))), "S2: times from the registry");

            Item bad = V301Data.Script("Registry only 2");
            bad.State = State.Failed;
            V301Data.Info(bad, InfoKeys.ScriptResultAsDevice, "Success, 0, 2026-12-15T22:00:03Z");
            V301Data.Info(bad, InfoKeys.ScriptResultAsUser, "Failed, 5, 2026-12-15T22:05:19Z");
            Finder.Run(Sess(Modes.Intune, bad), T0.AddMinutes(30), false);
            T.Check(bad.Verdict == null && bad.State == State.Failed, "S2: a user error code other than 0 stays failed");
        }

        // S6
        static void RunAsSystem()
        {
            Item it = Rerun("As system");
            V301Data.Info(it, InfoKeys.ImeRunAsSystem, "yes");
            Finder.Run(Sess(Modes.Intune, it), T0.AddMinutes(30), false);
            T.Check(it.Verdict != null && it.Verdict.Why.Contains("The policy needs be run as System"), "S6: S1 names the run as System");

            Item only = V301Data.Script("Only", A(0, 9, State.Failed, 0, "User"));
            V301Data.Info(only, InfoKeys.ImeRunAsSystem, "yes");
            Finder.Run(Sess(Modes.Intune, only), T0.AddMinutes(30), false);
            T.Check(only.Verdict != null && only.Verdict.Why.Contains("The policy needs be run as System"), "S6: S4 names it too");
        }

        static void Details()
        {
            string full = "{\"Version\":1,\"SigningCode\":649,\"EncryptionCode\":650,\"SigningMsg\":\"(Success)\",\"EncryptionMsg\":\"(Success)\",\"ErrorCode\":0}";
            T.Eq("ErrorCode 0, signing ok", ImeFailDetails.Parse(full), "details: all good");
            T.Eq("ErrorCode 0, signing ok", ImeFailDetails.Parse(full.Substring(0, full.IndexOf("\"EncryptionMsg\"") - 1) + ",\"ErrorCode\":0}"), "details: without the encryption message");
            T.Eq("signing ok", ImeFailDetails.Parse(full.Substring(0, full.IndexOf("\"EncryptionMsg\"") + 20)), "details: cut JSON is read as far as it goes");
            string bad = "{\"SigningMsg\":\"(Failure), bad\",\"EncryptionMsg\":\"(Failure)\",\"ErrorCode\":-2147024891,\"ExecutionMsg\":\"it broke\"}";
            string r = ImeFailDetails.Parse(bad);
            T.Check(r != null && r.StartsWith("ErrorCode -2147024891, signing failed: (Failure); bad, encryption failed: (Failure), message: it broke"), "details: failures and message");
            T.Check(ImeFailDetails.Parse("nothing") == null && ImeFailDetails.Parse(null) == null, "details: nothing to read");
            T.Check(ImeFailDetails.Parse(new string('x', 5000) + full).Length <= 300, "details: at most 300 characters");
            ScriptResult sr = ScriptResult.Parse("Failed, 0x80070005, 2026-12-15T22:05:19Z");
            T.Check(sr != null && !sr.Success && sr.ErrorCode == unchecked((int)0x80070005) && sr.TimeUtc.HasValue, "script result parsed");
            T.Check(ScriptResult.Parse("What") == null && ScriptResult.Parse("") == null, "script result: nothing to read");
        }

        // S7: the agent's own script, from a session of the agent.
        static void AgentScript()
        {
            Item it = V301Data.Script(AddCustomerRun.ScriptName, A(0, 3, State.Succeeded, 0, "Device"), A(310, 9, State.Failed, null, "User"));
            Ev(it, 312, "Script error: The remote name could not be resolved: 'contoso.blob.core.windows.net'", 2);
            Session s = Sess(Modes.Agent, it);
            Finder.Run(s, T0.AddMinutes(30), false);
            T.Eq(State.Succeeded, it.State, "S7: the agent script is done");
            T.Check(it.Verdict != null && it.Verdict.Code == VerdictCodes.DoneWithNote, "S7: with a note");
            Finding w = Find(s, FindingKinds.ScriptRerun);
            T.Check(w != null && w.Severity == 1 && w.Message.Contains("no network for a moment"), "S7: its own finding stays");
            T.Check(Find(s, FindingKinds.Reconciled) == null, "S7: no second finding");
            T.Check(Find(s, FindingKinds.Failed) == null, "S7: no Failed finding");

            // Not from the agent: stays a plain failure.
            Item n = V301Data.Script(AddCustomerRun.ScriptName, A(0, 3, State.Succeeded, 0, "Device"), A(310, 9, State.Failed, null, "User"));
            Ev(n, 312, "Script error: The remote name could not be resolved: 'contoso.blob.core.windows.net'", 2);
            Finder.Run(Sess(Modes.Intune, n), T0.AddMinutes(30), false);
            T.Eq(State.Failed, n.State, "S7: not from the agent: failed");
        }

        static void Idempotent()
        {
            Item a = Rerun("One");
            Item b = V301Data.Script("Two", A(0, 3, State.Failed, 1, "Device"));
            b.Key = MdmWatch.ScriptKey("5e8a1c3d-5b7f-4a9e-8c2d-1f3b5d7e9a02");
            Ev(b, 2, "Script error: Boom", 2);
            Item c = V301Data.Script("Three", A(0, 9, State.Failed, 0, "Device"));
            c.Key = MdmWatch.ScriptKey("6e8a1c3d-5b7f-4a9e-8c2d-1f3b5d7e9a03");
            Session s = Sess(Modes.Intune, a, b, c);
            DateTime now = T0.AddMinutes(30);
            Finder.Run(s, now, false);
            string one = Fingerprint(s);
            Finder.Run(s, now, false);
            T.Eq(one, Fingerprint(s), "idempotent: a second run changes nothing");
            Session back = Session.FromJson(s.ToJson());
            Finder.Run(back, now, false);
            T.Eq(one, Fingerprint(back), "idempotent: save, load and run again gives the same");
            Finder.Run(back, now, false);
            T.Eq(one, Fingerprint(back), "idempotent: and once more");

            // The data changes: a second run takes the move back.
            Item first = s.Items[0];
            first.Attempts.RemoveAt(0);
            Finder.Run(s, now, false);
            T.Eq(State.Failed, first.State, "a change in the data takes the move back");
            T.Check(first.Verdict != null && first.Verdict.Code == VerdictCodes.ReportedFailedNoError || first.Verdict == null, "and the verdict follows the data");
        }

        // R1 and R2
        static void Remediations()
        {
            Item r = new Item();
            r.Key = RemediationKeys.Key("8f1c2a3e-0000-4000-8000-00000000d00d");
            r.Name = "Contoso disk check";
            r.Kind = RemediationKeys.Kind;
            r.PhaseKey = RemediationKeys.Phase;
            r.FirstUtc = r.LastUtc = T0;
            r.State = State.Failed;
            r.StateUtc = T0.AddMinutes(14);
            V301Data.Info(r, InfoKeys.RemediationResultAsDevice, RemediationResult.Format("No issue", 0, T0.AddMinutes(10), false, false));
            V301Data.Info(r, InfoKeys.RemediationResultAsUser, RemediationResult.Format("Remediation failed", 0, T0.AddMinutes(14), true, false));
            Session s = Sess(Modes.Intune, r);
            Finder.Run(s, T0.AddHours(1), false);
            T.Eq(State.Succeeded, r.State, "R1: a failed report without a code after a good run is done");
            T.Check(r.Verdict != null && r.Verdict.Code == VerdictCodes.DoneWithNote, "R1: done with a note");
            T.Check(r.Verdict.What.Contains("for the device at " + Lt(600)) && r.Verdict.What.Contains("No issue") && r.Verdict.What.Contains("for the user at " + Lt(840)), "R1: both runs named");
            T.Check(r.Verdict.Todo.Contains("device groups"), "R1: what to do");

            Item r2 = new Item();
            r2.Key = RemediationKeys.Key("9f1c2a3e-0000-4000-8000-00000000d00d");
            r2.Name = "Contoso disk check 2";
            r2.Kind = RemediationKeys.Kind;
            r2.PhaseKey = RemediationKeys.Phase;
            r2.FirstUtc = r2.LastUtc = T0;
            r2.State = State.Failed;
            V301Data.Info(r2, InfoKeys.RemediationResultAsDevice, RemediationResult.Format("No issue", 0, T0.AddMinutes(10), false, false));
            V301Data.Info(r2, InfoKeys.RemediationResultAsUser, RemediationResult.Format("Failed", 5, T0.AddMinutes(14), true, false));
            Finder.Run(Sess(Modes.Intune, r2), T0.AddHours(1), false);
            T.Eq(State.Failed, r2.State, "R2: a failure with an error code stays failed");
            T.Check(r2.Verdict != null && r2.Verdict.Code == VerdictCodes.FailedClear && r2.Verdict.What.Contains("device") && r2.Verdict.What.Contains("user"), "R2: names both runs");

            Item r3 = new Item();
            r3.Key = RemediationKeys.Key("af1c2a3e-0000-4000-8000-00000000d00d");
            r3.Name = "Contoso disk check 3";
            r3.Kind = RemediationKeys.Kind;
            r3.PhaseKey = RemediationKeys.Phase;
            r3.FirstUtc = r3.LastUtc = T0;
            r3.State = State.Failed;
            V301Data.Info(r3, InfoKeys.RemediationResultAsDevice, RemediationResult.Format("No issue", 0, T0.AddMinutes(10), false, false));
            V301Data.Info(r3, InfoKeys.RemediationResultAsUser, RemediationResult.Format("Remediation failed", 0, T0.AddMinutes(14), true, true));
            Finder.Run(Sess(Modes.Intune, r3), T0.AddHours(1), false);
            T.Check(r3.State == State.Failed && r3.Verdict != null && r3.Verdict.Code == VerdictCodes.FailedClear, "R2: a script error stays failed");

            Item one = new Item();
            one.Key = RemediationKeys.Key("bf1c2a3e-0000-4000-8000-00000000d00d");
            one.Kind = RemediationKeys.Kind;
            one.PhaseKey = RemediationKeys.Phase;
            one.FirstUtc = one.LastUtc = T0;
            one.State = State.Failed;
            V301Data.Info(one, InfoKeys.RemediationResultAsUser, RemediationResult.Format("Remediation failed", 0, T0.AddMinutes(14), true, false));
            Finder.Run(Sess(Modes.Intune, one), T0.AddHours(1), false);
            T.Check(one.Verdict == null && one.State == State.Failed, "one context only: no verdict");

            RemediationResult p = RemediationResult.Parse(RemediationResult.Format("No issue", 0, T0, false, false));
            T.Check(p != null && p.Status == "No issue" && !p.Failed && p.TimeUtc == T0, "the result text reads back");
            T.Check(RemediationResult.Parse("junk") == null, "junk is not a result");

            T.Check(!RemediationWatch.HasScriptError("Result:\n  Remediation error: \n  Detection output: x"), "an empty error line is no script error");
            T.Check(RemediationWatch.HasScriptError("Result:\n  Remediation error: Access denied\n  Detection output: x"), "text after the label is an error");
            T.Check(RemediationWatch.HasScriptError("Result:\n  Remediation error:\n      line one\n  Detection output: x"), "lines below the label are an error");
        }
    }
}
