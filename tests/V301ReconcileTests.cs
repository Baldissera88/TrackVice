namespace TrackVice.Tests
{
    using System;

    // 3.0.1: Reconciler.Set and Apply with made-up verdicts. The rules of other kinds are tested with their own data.
    public static class V301ReconcileTests
    {
        static readonly DateTime T0 = V301Data.T0;

        static Item App(State st, int? percent)
        {
            Item i = new Item();
            i.Key = "app:contoso";
            i.Name = "Contoso Reader";
            i.Kind = Kinds.Win32App;
            i.PhaseKey = Phases.DeviceSetup;
            i.FirstUtc = i.LastUtc = T0;
            i.StartUtc = T0;
            i.State = st;
            i.StateUtc = T0;
            i.Percent = percent;
            return i;
        }

        static Verdict V(string code, State st)
        {
            Verdict v = new Verdict();
            v.Code = code;
            v.State = st;
            v.Chip = "Chip";
            v.What = "What.";
            v.Why = "Why.";
            v.Todo = "Todo.";
            return v;
        }

        public static void Run()
        {
            Moves();
            Percent();
            Findings();
            Restore();
        }

        static void Moves()
        {
            // The three moves.
            Item a = App(State.Failed, null);
            Reconciler.Set(a, V(VerdictCodes.DoneWithNote, State.Succeeded));
            T.Eq(State.Succeeded, a.State, "Failed to Succeeded");
            T.Check(a.Verdict != null && a.Verdict.Code == VerdictCodes.DoneWithNote, "the verdict is kept");
            Item b = App(State.Installing, 100);
            Reconciler.Set(b, V(VerdictCodes.InstalledWaiting, State.Pending));
            T.Eq(State.Pending, b.State, "Installing to Pending");
            Item b2 = App(State.Downloading, 40);
            Reconciler.Set(b2, V(VerdictCodes.CspRetrying, State.Pending));
            T.Eq(State.Pending, b2.State, "Downloading to Pending");
            Item c = App(State.Pending, null);
            Reconciler.Set(c, V(VerdictCodes.DoneEspLag, State.Succeeded));
            T.Eq(State.Succeeded, c.State, "Pending to Succeeded");
            Item d = App(State.Installing, null);
            Reconciler.Set(d, V(VerdictCodes.DoneEspLag, State.Succeeded));
            T.Eq(State.Succeeded, d.State, "Installing to Succeeded");

            // The moves that do not exist.
            Item e = App(State.Succeeded, 100);
            Reconciler.Set(e, V(VerdictCodes.FailedClear, State.Failed));
            T.Eq(State.Succeeded, e.State, "Succeeded never goes back to Failed");
            Item f = App(State.Pending, null);
            Reconciler.Set(f, V(VerdictCodes.FailedClear, State.Failed));
            T.Eq(State.Pending, f.State, "Pending never becomes Failed");
            Item g = App(State.Failed, null);
            Reconciler.Set(g, V(VerdictCodes.InstalledWaiting, State.Pending));
            T.Eq(State.Failed, g.State, "Failed does not become Pending");
            Item h = App(State.WaitingReboot, 100);
            Reconciler.Set(h, V(VerdictCodes.InstalledWaiting, State.Pending));
            T.Eq(State.WaitingReboot, h.State, "a restart is never moved");
            Item k = App(State.Skipped, null);
            Reconciler.Set(k, V(VerdictCodes.DoneEspLag, State.Succeeded));
            T.Eq(State.Skipped, k.State, "a skipped item stays skipped");

            // Nothing happens for null.
            Reconciler.Set(null, V("x", State.Succeeded));
            Reconciler.Set(a, null);
            T.Eq(State.Succeeded, a.State, "a null verdict changes nothing");

            // The time of the state does not move.
            Item l = App(State.Failed, null);
            l.StateUtc = T0.AddMinutes(3);
            Reconciler.Set(l, V(VerdictCodes.DoneWithNote, State.Succeeded));
            T.Eq(T0.AddMinutes(3), l.StateUtc, "StateUtc stays");

            // The exit code of a script moved to done is the one of its last success.
            Item m = V301Data.Script("Run", new object[] { 0, 3, State.Succeeded, 0, "Device" }, new object[] { 10, 3, State.Failed, 2, "Device" });
            m.ExitCode = 2;
            Reconciler.Set(m, V(VerdictCodes.DoneWithNote, State.Succeeded));
            T.Eq(0L, m.ExitCode ?? -1, "exit code of the success");
        }

        static void Percent()
        {
            Item a = App(State.Installing, 100);
            Reconciler.Set(a, V(VerdictCodes.InstalledWaiting, State.Pending));
            T.Check(a.Percent == null, "the percent goes");
            Item b = App(State.Installing, 40);
            Verdict v = V(VerdictCodes.CspRetrying, State.Pending);
            v.KeepPercent = true;
            Reconciler.Set(b, v);
            T.Eq(40, b.Percent ?? -1, "KeepPercent keeps it");
            Item c = App(State.Failed, null);
            Reconciler.Set(c, V(VerdictCodes.DoneWithNote, State.Succeeded));
            T.Eq(100, c.Percent ?? -1, "Succeeded shows 100");
            Item d = App(State.Succeeded, 100);
            Reconciler.Set(d, V(VerdictCodes.DoneEspLag, State.Succeeded));
            T.Eq(100, d.Percent ?? -1, "Succeeded keeps 100");
        }

        // A verdict that holds an item for good is not made here; the findings are the same for any verdict code.
        static void Findings()
        {
            Item it = V301Data.Script("Rerun", new object[] { 0, 3, State.Succeeded, 0, "Device" }, new object[] { 310, 9, State.Failed, null, "User" });
            Session s = V301ScriptTests.Sess(Modes.Intune, it);
            System.Collections.Generic.List<Finding> list = new System.Collections.Generic.List<Finding>();
            Reconciler.Apply(s, T0.AddHours(1), list);
            T.Eq(1, list.Count, "one finding for one verdict");
            Finding f = list[0];
            T.Eq(FindingKinds.Reconciled, f.Kind, "the kind");
            T.Eq(0, f.Severity, "severity 0 when nothing needs attention");
            T.Check(f.Message.Contains(it.Verdict.What) && f.Message.Contains(it.Verdict.Why), "the message holds what and why");
            T.Eq(it.Verdict.Todo, f.Hint, "the hint is what to do");
            T.Check(!OverviewModel.WorthActing(f), "it is not worth acting on");

            // No rule, no verdict, no finding.
            Item plain = App(State.Installing, 10);
            Session p = V301ScriptTests.Sess(Modes.Intune, plain);
            list.Clear();
            Reconciler.Apply(p, T0.AddHours(1), list);
            T.Check(plain.Verdict == null && list.Count == 0 && plain.State == State.Installing && plain.Percent == 10, "an item no rule matches is left alone");
            Reconciler.Apply(null, T0, list);
            Reconciler.Apply(p, T0, null);
            T.Check(Reconciler.For(p, null, T0) == null, "no item, no verdict");

            // Kinds without a rule.
            Item pol = App(State.Failed, null);
            pol.Kind = Kinds.Policy;
            T.Check(Reconciler.For(p, pol, T0) == null, "a policy has no verdict in 3.0.1");
        }

        // The pass puts back what it moved before it decides again, so a change of the data takes effect.
        static void Restore()
        {
            Item it = V301Data.Script("Rerun", new object[] { 0, 3, State.Succeeded, 0, "Device" }, new object[] { 310, 9, State.Failed, null, "User" });
            Session s = V301ScriptTests.Sess(Modes.Intune, it);
            Reconciler.Apply(s, T0.AddHours(1), null);
            T.Eq(State.Succeeded, it.State, "moved");
            Reconciler.Apply(s, T0.AddHours(1), null);
            T.Eq(State.Succeeded, it.State, "moved again, the same");
            it.Attempts[0].State = State.Failed;
            Reconciler.Apply(s, T0.AddHours(1), null);
            T.Eq(State.Failed, it.State, "no earlier success any more: back to failed");
            T.Check(it.Verdict != null && it.Verdict.Code == VerdictCodes.ReportedFailedNoError || it.Verdict == null, "and the verdict follows");
            it.Attempts[0].State = State.Succeeded;
            Reconciler.Apply(s, T0.AddHours(1), null);
            it.State = State.Installing;
            Reconciler.Apply(s, T0.AddHours(1), null);
            T.Check(it.State != State.Failed, "a state something else set in between is not put back");
        }
    }
}
