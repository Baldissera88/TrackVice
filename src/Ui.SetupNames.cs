namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Windows.Forms;

    // The Names cards of Set up a customer: every name the guide makes, shown before it is made. The storage names are on
    // the Storage step, the Intune and SCCM names on the Devices step, the Key Vault secret on the Customer step. Each
    // name can be edited, is checked as it is typed, and is asked about (is it free?) a moment after typing stops. What is
    // there already is used, and its name wins over the suggestion.
    sealed partial class SetupWizardDialog
    {
        // The naming style of this window, read once. The demo shows the CAF style.
        NamingPattern naming;
        // The boxes of the names, kept between pages so typing is not lost: one per card and kind.
        readonly Dictionary<string, TextBox> nameBoxes = new Dictionary<string, TextBox>();
        readonly Dictionary<string, ThemedField> nameFields = new Dictionary<string, ThemedField>();
        // Every name box has the width of the other boxes of the guide.
        const int NameWidth = 300;
        readonly Dictionary<string, SettingRow> nameRows = new Dictionary<string, SettingRow>();
        System.Windows.Forms.Timer nameTimer;
        NamePlan nameAsk;
        Func<INameAvailability> nameCheck;
        // Counts the edits, so an answer for a name that was changed since is dropped.
        int nameEdits;
        // The Names card of the Devices step and what it was made for.
        readonly HashSet<string> namesOpen = new HashSet<string>();
        NamePlan devNames;
        string devNamesKey = "";
        bool devNamesLooked;

        NamingPattern NamingStyle
        {
            get
            {
                if (naming == null)
                {
                    try { naming = demo ? NamingPattern.Of(NamingPattern.Caf) : NamingPattern.Load(); }
                    catch (Exception) { naming = NamingPattern.Of(NamingPattern.Classic); }
                }
                return naming;
            }
        }

        static string Key(string card, NameKind kind)
        {
            return card + ":" + kind;
        }

        // The card: one row per name. card tells the boxes of the Storage and the Devices step apart.
        void NamesCard(List<Control> l, string card, string intro, NamePlan names, Func<INameAvailability> check, Action changed)
        {
            if (names == null || names.Rows.Count == 0) return;
            // Most people take the suggested names: they are folded away until a name is wrong or Change names is chosen.
            if (!namesOpen.Contains(card) && names.Problem() == null)
            {
                List<string> shown = new List<string>();
                foreach (NameRow n in names.Rows) if (n.Kind != NameKind.Container) shown.Add(n.Value);
                string cardId = card;
                l.Add(Row(Glyphs2.Folder, "Names", string.Join(", ", shown.ToArray()), SmallButton("Change names", delegate { namesOpen.Add(cardId); Rebuild(); })));
                return;
            }
            l.Add(new SectionTitle("Names"));
            if (!string.IsNullOrEmpty(intro)) l.Add(Row(Glyphs.Info, "What is made", intro, null));
            foreach (NameRow r in names.Rows)
            {
                NameRow row = r;
                string key = Key(card, r.Kind);
                SettingRow s;
                if (r.Kind == NameKind.Container)
                {
                    s = Row(Glyphs2.Folder, r.Label, r.Value + "\n" + r.FixedWhy, null);
                    s.Value = "Fixed";
                }
                else if (r.Fixed || r.Reused)
                {
                    s = Row(Glyph(r.Kind), r.Label, r.Line, null);
                    s.Value = r.Value;
                    s.Good = r.Reused;
                }
                else
                {
                    ThemedField b = NameBox(key, names, r.Kind, check, changed);
                    Control right = b;
                    if (r.Taken && r.Alternatives.Count > 0)
                        right = new NameStack(b, SmallButton("Use " + r.Alternatives[0], delegate { UseAlternative(key, names, row.Kind, check, changed); }));
                    s = Row(Glyph(r.Kind), r.Label, r.Line, right);
                }
                nameRows[key] = s;
                l.Add(s);
            }
        }

        static string Glyph(NameKind kind)
        {
            switch (kind)
            {
                case NameKind.ResourceGroup: case NameKind.StorageAccount: case NameKind.Container: return Glyphs2.Folder;
                case NameKind.IntuneScript: case NameKind.Remediation: return Glyphs2.Code;
                case NameKind.EntraGroup: return Glyphs2.Device;
                case NameKind.KeyVaultSecret: return Glyphs.Shield;
            }
            return Glyphs2.Apps;
        }

        ThemedField NameBox(string key, NamePlan names, NameKind kind, Func<INameAvailability> check, Action changed)
        {
            TextBox b;
            ThemedField f;
            NameRow r = names.Row(kind);
            if (!nameBoxes.TryGetValue(key, out b))
            {
                b = new TextBox();
                b.Font = Fonts.Ui;
                b.AccessibleName = r.Label;
                f = Kept(new ThemedField(b, NameWidth));
                f.ApplyTheme(theme);
                nameBoxes[key] = b;
                nameFields[key] = f;
            }
            f = nameFields[key];
            // The box follows the plan it shows now: a new plan (another subscription, customer) gets its own handler.
            b.Tag = new NameBinding(names, kind, check, changed);
            if (b.Text != r.Value) { filling = true; b.Text = r.Value; filling = false; }
            b.TextChanged -= NameTyped;
            b.TextChanged += NameTyped;
            b.MaxLength = Math.Max(1, global::TrackVice.Naming.MaxLength(kind));
            return f;
        }

        // The name box with Use under it, right-aligned, so the box stays where the boxes of the other rows are.
        sealed class NameStack : Panel, IThemed
        {
            readonly Control top, under;

            public NameStack(Control box, Control button)
            {
                top = box;
                under = button;
                Width = Math.Max(box.Width, button.Width);
                Height = box.Height + Dpi.S(6) + button.Height;
                box.Location = new System.Drawing.Point(Width - box.Width, 0);
                button.Location = new System.Drawing.Point(Width - button.Width, box.Height + Dpi.S(6));
                Controls.Add(box);
                Controls.Add(button);
            }

            public void ApplyTheme(Theme t)
            {
                BackColor = t.Card;
                IThemed a = top as IThemed, b = under as IThemed;
                if (a != null) a.ApplyTheme(t);
                if (b != null) b.ApplyTheme(t);
            }
        }

        sealed class NameBinding
        {
            public readonly NamePlan Names;
            public readonly NameKind Kind;
            public readonly Func<INameAvailability> Check;
            public readonly Action Changed;

            public NameBinding(NamePlan names, NameKind kind, Func<INameAvailability> check, Action changed)
            {
                Names = names;
                Kind = kind;
                Check = check;
                Changed = changed;
            }
        }

        void NameTyped(object sender, EventArgs e)
        {
            if (filling) return;
            TextBox b = sender as TextBox;
            NameBinding nb = b != null ? b.Tag as NameBinding : null;
            if (nb == null) return;
            bool wasTaken = nb.Names.Row(nb.Kind).Taken;
            if (!nb.Names.Edit(nb.Kind, b.Text)) return;
            nameEdits++;
            if (nb.Changed != null) nb.Changed();
            // A box that showed Use for a taken name loses the button: the page is drawn again after typing stops.
            ShowNameLines(nb.Names, wasTaken);
            Nav();
            AskLater(nb.Names, nb.Check);
        }

        // Puts the line under each name in line with the plan, without drawing the page again, so the box keeps its focus.
        void ShowNameLines(NamePlan names, bool redraw)
        {
            foreach (NameRow r in names.Rows)
                foreach (KeyValuePair<string, SettingRow> kv in nameRows)
                    if (kv.Key.EndsWith(":" + r.Kind, StringComparison.Ordinal) && kv.Value.Desc != r.Line && !r.Fixed && !r.Reused)
                    {
                        kv.Value.Desc = r.Line;
                        kv.Value.Invalidate();
                        redraw = true;
                    }
            if (redraw) Relayout();
        }

        // Asks about the names a moment after typing stops.
        void AskLater(NamePlan names, Func<INameAvailability> check)
        {
            nameAsk = names;
            nameCheck = check;
            if (demo) { AskNames(); return; }
            if (nameTimer == null)
            {
                nameTimer = new System.Windows.Forms.Timer();
                nameTimer.Interval = 700;
                nameTimer.Tick += delegate { nameTimer.Stop(); AskNames(); };
                FormClosed += delegate { nameTimer.Stop(); nameTimer.Dispose(); };
            }
            nameTimer.Stop();
            nameTimer.Start();
        }

        void AskNames()
        {
            NamePlan names = nameAsk;
            Func<INameAvailability> make = nameCheck;
            if (names == null || make == null || IsDisposed) return;
            List<NameKind> kinds = names.ToCheck();
            if (kinds.Count == 0) return;
            INameAvailability check;
            try { check = make(); }
            catch (Exception) { return; }
            if (check == null) return;
            int edits = nameEdits;
            List<string> asked = new List<string>();
            List<NameCheck> answers = new List<NameCheck>();
            List<List<string>> frees = new List<List<string>>();
            NamingContext ctx = names.Context;
            NamingPattern pat = names.Pattern;
            foreach (NameKind k in kinds) asked.Add(names.Row(k).Value);
            List<string> suggested = new List<string>();
            foreach (NameKind k in kinds) suggested.Add(names.Row(k).Suggested);
            Action ask = delegate
            {
                for (int i = 0; i < kinds.Count; i++)
                {
                    List<string> free = new List<string>();
                    answers.Add(NamePlan.Ask(check, kinds[i], asked[i], ctx, pat, suggested[i], free));
                    frees.Add(free);
                }
            };
            Action take = delegate
            {
                if (IsDisposed || edits != nameEdits) return;
                bool redraw = false;
                for (int i = 0; i < kinds.Count && i < answers.Count; i++)
                {
                    bool was = names.Row(kinds[i]).Taken;
                    names.Take(kinds[i], asked[i], answers[i], frees[i]);
                    if (names.Row(kinds[i]).Taken != was) redraw = true;
                }
                if (names == devNames) KeepNames();
                if (cplan != null && names == cplan.Names) { cplan.TakeNames(); RefreshPlanRow(cplan); }
                if (redraw) RedrawKeepingFocus();
                else ShowNameLines(names, false);
                Nav();
            };
            if (demo) { ask(); take(); return; }
            Thread th = new Thread(delegate ()
            {
                try { ask(); }
                catch (Exception) { return; }
                BeginInvokeSafe(take);
            });
            th.IsBackground = true;
            th.Start();
        }

        // Draws the page again, and gives the focus back to the name box that had it.
        void RedrawKeepingFocus()
        {
            TextBox had = null;
            foreach (TextBox b in nameBoxes.Values) if (b.Focused) had = b;
            int at = had != null ? had.SelectionStart : 0;
            Rebuild();
            if (had != null && !had.IsDisposed && had.Parent != null)
            {
                had.Focus();
                had.SelectionStart = Math.Min(at, had.Text.Length);
            }
        }

        void UseAlternative(string key, NamePlan names, NameKind kind, Func<INameAvailability> check, Action changed)
        {
            if (!names.UseAlternative(kind)) return;
            nameEdits++;
            if (changed != null) changed();
            TextBox b;
            if (nameBoxes.TryGetValue(key, out b)) { filling = true; b.Text = names.Row(kind).Value; filling = false; }
            Later();
            AskLater(names, check);
        }

        // ---------- Storage ----------

        // The names of the storage account in the customer's Azure, when a new one is made or one that is there is used.
        void StorageNames(List<Control> l)
        {
            if (cplan == null || cplan.Names == null || state.StorageDone) return;
            StoragePlan p = cplan;
            NamesCard(l, "storage", null, p.Names, delegate
            {
                if (p.Subscription == null) return null;
                return new GroupsFirst(p, new CloudNameAvailability(ArmApi(), p.Subscription.Id, null));
            }, delegate { p.TakeNames(); RefreshPlanRow(p); });
        }

        // A resource group is looked up in the list read with the plan, so no request is needed for it.
        sealed class GroupsFirst : INameAvailability
        {
            readonly StoragePlan plan;
            readonly INameAvailability inner;

            public GroupsFirst(StoragePlan plan, INameAvailability inner)
            {
                this.plan = plan;
                this.inner = inner;
            }

            public NameCheck Check(NameKind kind, string name)
            {
                if (kind == NameKind.ResourceGroup && plan.Groups.Count > 0 && global::TrackVice.Naming.Problem(kind, name) == null)
                {
                    foreach (string g in plan.Groups)
                        if (string.Equals(g, name, StringComparison.OrdinalIgnoreCase))
                            return NameCheck.Of(NameState.Exists, "It is in the subscription" + (plan.Subscription != null ? " " + plan.Subscription.Name : "") + ".");
                    return NameCheck.Of(NameState.Free, "A new resource group.");
                }
                return inner.Check(kind, name);
            }
        }

        string StorageNamesProblem()
        {
            if (cplan == null || cplan.Names == null || state.StorageDone || cplan.Existing != null) return "";
            return cplan.Names.Problem() ?? "";
        }

        // ---------- Devices ----------

        // The Names card of the Devices step for what it makes now: the platform script and its group (Intune), the
        // remediation and its group (status through Intune), or the package (task sequence).
        NamePlan DeviceNames()
        {
            string t = state.Target;
            string sub = TsSub;
            bool intunePart = !UsesWays || sub == SetupWays.Intune;
            bool intune = intunePart && SetupWizard.UsesIntune(t) && !(state.DevicesDone && !UsesWays);
            bool script = intune && run.Work == null;
            bool group = intune && t == SetupWizard.TargetAutopilot;
            bool remediation = intune && run.Work != null;
            bool package = UsesWays && sub == SetupWays.TaskSequence;
            string key = state.Customer + "|" + script + group + remediation + package;
            if (devNames == null || key != devNamesKey)
            {
                run.FillNamesFromCustomer();
                NamingContext ctx = new NamingContext();
                ctx.Customer = state.Customer;
                ctx.OwnOrganization = OwnOrg;
                devNames = NamePlan.ForDevices(ctx, NamingStyle, script, group, remediation, package, false);
                devNames.Restore(state.Names);
                devNamesKey = key;
                devNamesLooked = false;
            }
            run.DeviceNames = devNames.Rows.Count > 0 ? devNames : null;
            return devNames;
        }

        void DeviceNamesCard(List<Control> l)
        {
            NamePlan names = DeviceNames();
            if (names.Rows.Count == 0) return;
            bool needsIntune = names.Has(NameKind.IntuneScript) || names.Has(NameKind.EntraGroup) || names.Has(NameKind.Remediation);
            if (needsIntune && IntuneReady && !devNamesLooked) LookForDeviceNames(names);
            NamesCard(l, "devices", needsIntune && !IntuneReady ? "After the sign-in TrackVice looks for what is there already and uses it." : null, names, delegate
            {
                if (!IntuneReady) return null;
                WebSignIn g = graphIn;
                return new CloudNameAvailability(null, null, new IntuneSetup(web, g.Token), web, g.Token);
            }, KeepNames);
        }

        // The names of the Devices card go into the state as they are typed, so the plan of the step and a run opened
        // again use them.
        void KeepNames()
        {
            if (devNames == null) return;
            NamePlan keep = new NamePlan(devNames.Context, devNames.Pattern);
            foreach (NameRow r in devNames.Rows) if (!r.Reused && r.Problem == null && !r.Taken) keep.Rows.Add(r);
            keep.Keep(state.Names);
            SaveState();
        }

        // Finds the platform script of this customer and asks about the other names, once per sign-in.
        void LookForDeviceNames(NamePlan names)
        {
            devNamesLooked = true;
            WebSignIn g = graphIn;
            string customer = state.Customer, known = state.ScriptId;
            string title = CustomerNames.ScriptTitleOf(book, customer);
            FoundScript found = null;
            Action look = delegate
            {
                if (!names.Has(NameKind.IntuneScript)) return;
                try { found = new IntuneSetup(web, g.Token).FindScriptFor(customer, known, title); }
                catch (Exception) { found = null; }
            };
            Action take = delegate
            {
                if (IsDisposed || names != devNames) return;
                if (found != null)
                    names.Reuse(NameKind.IntuneScript, found.Name, ScriptNames.Outdated(found, customer, found.Name)
                        ? "This customer's script; it gets this customer's description."
                        : "This customer's script in Intune.");
                Later();
                AskLater(names, delegate { return new CloudNameAvailability(null, null, new IntuneSetup(web, g.Token), web, g.Token); });
            };
            if (demo) { look(); take(); return; }
            Thread th = new Thread(delegate () { look(); BeginInvokeSafe(take); });
            th.IsBackground = true;
            th.Start();
        }

        string DeviceNamesProblem()
        {
            if (state.Step != SetupWizard.Devices) return "";
            NamePlan n = DeviceNames();
            return n.Rows.Count == 0 ? "" : n.Problem() ?? "";
        }

        // A storage account name that someone else has in Azure, in the demo.
        public const string DemoTakenName = "northwindtrackvice";

        // The demo of the Names card: typed over with a name that is taken, then scrolled to it.
        void DemoNames(string sel)
        {
            TextBox b;
            // The card is behind Change, folded: both are opened, as a person would.
            changing = true;
            namesOpen.Add("storage");
            Rebuild();
            if (sel == "names-taken" && nameBoxes.TryGetValue(Key("storage", NameKind.StorageAccount), out b)) b.Text = DemoTakenName;
            Rebuild();
            Nav();
            ShotScrollTo("Names");
        }

        // ---------- Customer ----------

        // The secret a customer gets in the Key Vault, when the customers are kept there. Its name is fixed.
        void VaultNameRow(List<Control> l)
        {
            string n = tName.Text.Trim();
            bool vault;
            try { vault = !demo && VaultSetupUi.HasAddress(); }
            catch (Exception) { vault = false; }
            if (!vault || n.Length == 0) return;
            SettingRow r = Row(Glyphs.Shield, NamePlan.LabelOf(NameKind.KeyVaultSecret), global::TrackVice.Naming.FixedReason(NameKind.KeyVaultSecret), null);
            r.Value = VaultCustomers.SecretName(n);
            l.Add(r);
        }
    }
}
