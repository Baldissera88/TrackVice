namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Runtime.Serialization;

    // A name kept in the state of Set up a customer: the one chosen on the Names card, so that running the guide again
    // makes and finds the same things.
    [DataContract(Namespace = "")]
    public sealed class SetupName
    {
        [DataMember(Order = 1)] public string Kind = "";
        [DataMember(Order = 2)] public string Name = "";
    }

    // One name on the Names card of Set up a customer.
    public sealed class NameRow
    {
        public NameKind Kind;
        public string Label = "";
        // What Naming.Suggest gives, and what is used: the suggestion, an edit, or the name of what is there.
        public string Suggested = "", Value = "";
        // The name the plan started with: the suggestion, or the next free one when the suggestion was taken.
        public string Initial = "";
        // Why the plan started with another name than the suggestion, or empty.
        public string Note = "";
        // Fixed: TrackVice finds it by this name, so it is shown and not edited, such as the containers.
        public bool Fixed;
        public string FixedWhy = "";
        // Something of this kind is there already and is used: its name wins over the suggestion.
        public bool Reused;
        public string ReusedWhy = "";
        // The answer of the availability check for CheckedName. Unknown until it is asked.
        public NameState State = NameState.Unknown;
        public string StateWhy = "";
        public string CheckedName = "";
        // Free names to use instead, when Value is taken.
        public List<string> Alternatives = new List<string>();

        public bool Edited
        {
            get { return !Fixed && !Reused && Value != Initial; }
        }

        // What is wrong with the name as typed, or null. A fixed or reused name is not checked: it is there.
        public string Problem
        {
            get { return Fixed || Reused ? null : Naming.Problem(Kind, Value); }
        }

        // The check answered for the name that is in the box now.
        public bool Current
        {
            get { return CheckedName == Value; }
        }

        public bool Taken
        {
            get { return !Fixed && !Reused && Current && State == NameState.Taken; }
        }

        public bool Exists
        {
            get { return Reused || (!Fixed && Current && State == NameState.Exists); }
        }

        public const string ReuseText = "Already exists, will be reused.";

        // One or two short lines for the card.
        public string Line
        {
            get
            {
                if (Reused) return ReuseText + (ReusedWhy.Length > 0 ? " " + ReusedWhy : "");
                if (Fixed) return FixedWhy;
                string p = Problem;
                if (p != null) return p;
                if (Taken) return (StateWhy.Length > 0 ? StateWhy : "The name " + Value + " is taken.") + (Alternatives.Count > 0 ? " Free: " + Alternatives[0] + "." : "");
                if (Exists) return ReuseText + (StateWhy.Length > 0 ? " " + StateWhy : "");
                string s = Edited ? "Your name. Suggested: " + Initial + "." : Note.Length > 0 ? Note : "Suggested.";
                if (Current && State == NameState.Free) s += StateWhy.Length > 0 ? " " + StateWhy : " Free.";
                else if (Current && State == NameState.Unknown && StateWhy.Length > 0) s += " Not checked: " + StateWhy;
                return s;
            }
        }
    }

    // The names Set up a customer makes, shown on the Names card before anything is made: the suggestion of Naming for
    // each, an edit, the check that the name is free, and the name of what is there already, which wins. The steps
    // that make things take their names from here. The storage names belong to the Storage step, the Intune and SCCM
    // names to the Devices step.
    public sealed class NamePlan
    {
        public NamingContext Context;
        public NamingPattern Pattern;
        public readonly List<NameRow> Rows = new List<NameRow>();

        public NamePlan(NamingContext ctx, NamingPattern pattern)
        {
            Context = ctx ?? new NamingContext();
            Pattern = pattern ?? NamingPattern.Of(NamingPattern.Classic);
        }

        public static string LabelOf(NameKind kind)
        {
            switch (kind)
            {
                case NameKind.ResourceGroup: return "Resource group";
                case NameKind.StorageAccount: return "Storage account";
                case NameKind.Container: return "Containers";
                case NameKind.IntuneScript: return "Intune platform script";
                case NameKind.EntraGroup: return "Entra group";
                case NameKind.Remediation: return "Remediation";
                case NameKind.SccmPackage: return "SCCM package";
                case NameKind.KeyVaultSecret: return "Key Vault secret";
            }
            return kind.ToString();
        }

        // The names of the customer's storage: resource group, storage account, and the containers, shown only.
        public static NamePlan ForStorage(NamingContext ctx, NamingPattern pattern)
        {
            NamePlan p = new NamePlan(ctx, pattern);
            p.Add(NameKind.ResourceGroup);
            p.Add(NameKind.StorageAccount);
            p.Add(NameKind.Container);
            return p;
        }

        // The names of the Devices step: the platform script and the group it makes (Intune), the remediation (status
        // through Intune), the package (task sequence) and the vault secret (customers kept in a Key Vault).
        public static NamePlan ForDevices(NamingContext ctx, NamingPattern pattern, bool script, bool group, bool remediation, bool package, bool vault)
        {
            NamePlan p = new NamePlan(ctx, pattern);
            if (script) p.Add(NameKind.IntuneScript);
            if (group) p.Add(NameKind.EntraGroup);
            if (remediation) p.Add(NameKind.Remediation);
            if (package) p.Add(NameKind.SccmPackage);
            if (vault) p.Add(NameKind.KeyVaultSecret);
            return p;
        }

        public NameRow Add(NameKind kind)
        {
            NameRow r = Row(kind);
            if (r != null) return r;
            r = new NameRow();
            r.Kind = kind;
            r.Label = LabelOf(kind);
            r.Fixed = Naming.IsFixed(kind);
            r.FixedWhy = Naming.FixedReason(kind) ?? "";
            r.Suggested = kind == NameKind.Container ? string.Join(", ", Naming.Containers) : Naming.Suggest(kind, Context, Pattern) ?? "";
            r.Value = r.Initial = r.Suggested;
            Rows.Add(r);
            return r;
        }

        public NameRow Row(NameKind kind)
        {
            foreach (NameRow r in Rows) if (r.Kind == kind) return r;
            return null;
        }

        public bool Has(NameKind kind)
        {
            return Row(kind) != null;
        }

        // The name to make or use. Without a row: the suggestion.
        public string Name(NameKind kind)
        {
            NameRow r = Row(kind);
            if (r == null) return Naming.Suggest(kind, Context, Pattern) ?? "";
            return kind == NameKind.Container ? Naming.Containers[0] : (r.Value ?? "").Trim();
        }

        // The name typed in the box. A fixed or reused one stays.
        public bool Edit(NameKind kind, string value)
        {
            NameRow r = Row(kind);
            if (r == null || r.Fixed || r.Reused) return false;
            string v = (value ?? "").Trim();
            if (v == r.Value) return false;
            r.Value = v;
            r.Alternatives.Clear();
            return true;
        }

        // Something of this kind is there and is used, with its name.
        public void Reuse(NameKind kind, string name, string why)
        {
            NameRow r = Row(kind) ?? Add(kind);
            if (string.IsNullOrEmpty(name)) return;
            r.Reused = true;
            r.ReusedWhy = why ?? "";
            r.Value = name;
            r.Alternatives.Clear();
        }

        public void NotReused(NameKind kind)
        {
            NameRow r = Row(kind);
            if (r == null || !r.Reused) return;
            r.Reused = false;
            r.ReusedWhy = "";
            r.Value = r.Initial;
        }

        // New suggestions after the context changed, such as another region or customer. Edits and reuse stay.
        public void Resuggest(NamingContext ctx)
        {
            if (ctx != null) Context = ctx;
            foreach (NameRow r in Rows)
            {
                if (r.Kind == NameKind.Container) continue;
                string next = Naming.Suggest(r.Kind, Context, Pattern) ?? "";
                // A suggestion that stays the same keeps the row, such as the next free storage account name.
                if (next == r.Suggested) continue;
                bool edited = r.Edited;
                r.Suggested = next;
                if (r.Fixed || (!edited && !r.Reused)) { r.Value = r.Initial = next; r.Note = ""; r.Alternatives.Clear(); }
                else if (!r.Reused) r.Initial = next;
            }
        }

        // The kinds whose names are asked about: not fixed, not reused, and valid as typed.
        public List<NameKind> ToCheck()
        {
            List<NameKind> l = new List<NameKind>();
            foreach (NameRow r in Rows) if (!r.Fixed && !r.Reused && r.Problem == null && !r.Current) l.Add(r.Kind);
            return l;
        }

        // Asks whether the name is free and, when it is taken, finds free ones to use instead. Away from the window:
        // the answer is taken with Take, on the window's thread, and only for the name that was asked about.
        public static NameCheck Ask(INameAvailability check, NameKind kind, string name, NamingContext ctx, NamingPattern pattern, string suggested, List<string> free)
        {
            NameCheck c;
            try { c = check != null ? check.Check(kind, name) : NameCheck.Of(NameState.Unknown, null); }
            catch (Exception ex) { c = NameCheck.Of(NameState.Unknown, ex.Message); }
            if (c == null) c = NameCheck.Of(NameState.Unknown, null);
            if (c.State == NameState.Taken && free != null)
                foreach (string a in AlternativesFor(kind, name, ctx, pattern, suggested, 5))
                {
                    if (free.Count >= 2) break;
                    NameCheck x;
                    try { x = check.Check(kind, a); }
                    catch (Exception) { continue; }
                    if (x != null && x.State != NameState.Taken) free.Add(a);
                }
            return c;
        }

        public void Take(NameKind kind, string name, NameCheck c, List<string> free)
        {
            NameRow r = Row(kind);
            if (r == null || c == null || r.Value != name) return;
            r.CheckedName = name;
            r.State = c.State;
            r.StateWhy = c.Reason ?? "";
            r.Alternatives = free ?? new List<string>();
        }

        // Asks for every name that was not asked about yet. For tests and the demo; the window asks one at a time.
        public void CheckAll(INameAvailability check)
        {
            foreach (NameKind k in ToCheck())
            {
                NameRow r = Row(k);
                List<string> free = new List<string>();
                NameCheck c = Ask(check, k, r.Value, Context, Pattern, r.Suggested, free);
                Take(k, r.Value, c, free);
            }
        }

        // The names to try instead of a taken one: the next ones of the pattern for the suggestion, else the name with a
        // number.
        public static List<string> AlternativesFor(NameKind kind, string name, NamingContext ctx, NamingPattern pattern, string suggested, int n)
        {
            if (Naming.IsFixed(kind)) return new List<string>();
            if (name == suggested) return Naming.Alternatives(kind, ctx, pattern, n);
            List<string> l = new List<string>();
            string sep = kind == NameKind.StorageAccount ? "" : kind == NameKind.ResourceGroup ? "-" : " ";
            for (int i = 2; l.Count < n && i < 100; i++)
            {
                string tail = sep + i.ToString("00", System.Globalization.CultureInfo.InvariantCulture);
                string b = name ?? "";
                int max = Naming.MaxLength(kind);
                if (b.Length + tail.Length > max) b = b.Substring(0, Math.Max(0, max - tail.Length));
                string s = Naming.Normalize(kind, b + tail);
                if (s.Length > 0 && s != name && !l.Contains(s) && Naming.Problem(kind, s) == null) l.Add(s);
            }
            return l;
        }

        // Uses the first free alternative of a taken name.
        public bool UseAlternative(NameKind kind)
        {
            NameRow r = Row(kind);
            if (r == null || r.Alternatives.Count == 0) return false;
            return Edit(kind, r.Alternatives[0]);
        }

        // What stops Next, as a sentence, or null: a name that breaks the rules, or one that is taken.
        public string Problem()
        {
            foreach (NameRow r in Rows)
            {
                string p = r.Problem;
                if (p != null) return r.Label + ": " + p;
                if (r.Taken) return r.Label + ": " + r.Value + " is taken." + (r.Alternatives.Count > 0 ? " Use " + r.Alternatives[0] + "." : " Type another name.");
            }
            return null;
        }

        // Keeps the names of the rows in the state, so a guide opened again uses them.
        public void Keep(List<SetupName> kept)
        {
            if (kept == null) return;
            foreach (NameRow r in Rows)
            {
                if (r.Fixed) continue;
                kept.RemoveAll(delegate (SetupName x) { return x.Kind == r.Kind.ToString(); });
                if (r.Value.Length == 0) continue;
                SetupName n = new SetupName();
                n.Kind = r.Kind.ToString();
                n.Name = r.Value;
                kept.Add(n);
            }
        }

        // Puts names kept in the state back into the boxes. Reuse found this time wins.
        public void Restore(List<SetupName> kept)
        {
            if (kept == null) return;
            foreach (NameRow r in Rows)
            {
                if (r.Fixed || r.Reused) continue;
                string v = Kept(kept, r.Kind);
                if (v != null && Naming.Problem(r.Kind, v) == null) r.Value = v;
            }
        }

        public static string Kept(List<SetupName> kept, NameKind kind)
        {
            if (kept == null) return null;
            foreach (SetupName n in kept) if (n != null && n.Kind == kind.ToString() && !string.IsNullOrEmpty(n.Name)) return n.Name;
            return null;
        }
    }
}
