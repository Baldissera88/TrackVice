namespace TrackVice
{
    using System;
    using System.Collections.Generic;
    using System.Windows.Forms;

    // Where the naming pattern is kept in the app, and how the default of this PC is decided: a PC with a customer or
    // Hosted storage set up keeps the classic names.
    public static class NamingUi
    {
        public static void Wire()
        {
            NamingPattern.Store = new PrefsSettingStore();
            NamingPattern.ExistingInstall = delegate
            {
                bool vault = false, kept = false, hosted = false;
                int customers = 0;
                try { customers = CustomerUi.Book.Count; } catch (Exception) { }
                try { hosted = OwnStorage.Load(new PrefsSecrets()) != null; } catch (Exception) { }
                try { vault = !string.IsNullOrEmpty(Prefs.Get("VaultAddress", null)); } catch (Exception) { }
                try { kept = !string.IsNullOrEmpty(Prefs.Get(SetupWizard.StatePref, null)); } catch (Exception) { }
                return NamingPattern.LooksExisting(customers, hosted, vault, kept);
            };
        }

        public static string StyleTitle(string style)
        {
            if (style == NamingPattern.Classic) return "Classic";
            if (style == NamingPattern.Custom) return "Custom";
            return "CAF";
        }

        public static string KindTitle(NameKind k)
        {
            switch (k)
            {
                case NameKind.ResourceGroup: return "Resource group";
                case NameKind.StorageAccount: return "Storage account";
                case NameKind.Container: return "Containers";
                case NameKind.IntuneScript: return "Platform script";
                case NameKind.EntraGroup: return "Group";
                case NameKind.Remediation: return "Remediation";
                case NameKind.SccmPackage: return "Package";
                case NameKind.KeyVaultSecret: return "Vault secret";
            }
            return k.ToString();
        }

        // The preview: each name for the sample customer, with why it is not valid or that it is fixed.
        public static string[][] Preview(NamingPattern p, NamingContext c)
        {
            List<string[]> l = new List<string[]>();
            foreach (NameKind k in Enum.GetValues(typeof(NameKind)))
            {
                string v;
                if (k == NameKind.Container) v = string.Join(", ", Naming.Containers) + "  (fixed)";
                else
                {
                    string s = Naming.Suggest(k, c, p);
                    string why = Naming.Problem(k, s);
                    v = s + (Naming.IsFixed(k) ? "  (fixed)" : "") + (why != null ? "  - " + why : "");
                }
                l.Add(new string[] { KindTitle(k), v });
            }
            return l.ToArray();
        }
    }

    public sealed partial class SettingsDialog
    {
        // Settings > Customers > Naming: the style, the templates of Custom and a preview for a sample customer.
        void BuildNaming(List<Control> l)
        {
            NamingPattern p = NamingPattern.Load();
            Segmented style = new Segmented("CAF", "Classic", "Custom");
            style.Selected = Math.Max(0, Array.IndexOf(NamingPattern.Styles, p.Style));
            TextBox prefix = Field(p.Prefix, Dpi.S(160), true), suffix = Field(p.Suffix, Dpi.S(160), true);
            Dictionary<NameKind, TextBox> fields = new Dictionary<NameKind, TextBox>();
            foreach (NameKind k in NamingPattern.Editable)
            {
                string t;
                p.Templates.TryGetValue(k, out t);
                fields[k] = Field(t, Dpi.S(300), true);
            }
            TextBox sample = Field("Contoso", Dpi.S(200), false);
            KeyTable preview = new KeyTable(false);
            SettingRow previewRow = new SettingRow(Glyphs.Info, "Preview", null, sample);
            List<Control> customOnly = new List<Control>();
            bool quiet = false;

            Action refresh = delegate
            {
                NamingContext c = new NamingContext();
                c.Customer = sample.Text.Trim().Length > 0 ? sample.Text.Trim() : "Contoso";
                c.Region = Arm.DefaultRegion;
                c.Environment = "prod";
                preview.SetRows(NamingUi.Preview(p, c));
                previewRow.Desc = "What Set up a customer suggests for " + c.Customer + " in West Europe, environment prod. Type another customer name to try it. Names that are taken get 02, 03 and on.";
                bool custom = p.Style == NamingPattern.Custom;
                foreach (Control x in customOnly) x.Enabled = custom;
                previewRow.Invalidate();
                Relayout();
            };
            Action save = delegate
            {
                if (quiet) return;
                p.Style = NamingPattern.Styles[Math.Max(0, Math.Min(2, style.Selected))];
                p.Prefix = prefix.Text;
                p.Suffix = suffix.Text;
                foreach (KeyValuePair<NameKind, TextBox> kv in fields) p.Templates[kv.Key] = kv.Value.Text;
                p.Save();
                refresh();
            };
            style.Changed += Safe.Wrap(delegate { save(); });
            prefix.TextChanged += Safe.Wrap(delegate { save(); });
            suffix.TextChanged += Safe.Wrap(delegate { save(); });
            foreach (TextBox b in fields.Values) b.TextChanged += Safe.Wrap(delegate { save(); });
            sample.TextChanged += Safe.Wrap(delegate { refresh(); });
            FlatButton bDefaults = SmallButton("Use the defaults", delegate
            {
                quiet = true;
                Dictionary<NameKind, string> d = NamingPattern.DefaultTemplates();
                foreach (KeyValuePair<NameKind, TextBox> kv in fields) kv.Value.Text = d[kv.Key];
                prefix.Text = "";
                suffix.Text = "";
                quiet = false;
                save();
            });

            l.Add(new SectionTitle("Naming"));
            SettingRow styleRow = Bind("naming", new SettingRow(Glyphs2.Code, "Naming", null, style));
            l.Add(styleRow);
            SettingRow[] customRows =
            {
                new SettingRow(Glyphs2.Code, "Resource group", "Template. Tokens: {customer} {region} {env} {nn}.", fields[NameKind.ResourceGroup]),
                new SettingRow(Glyphs2.Code, "Storage account", "Template. Lowercase letters and digits only, 3 to 24; the rest is left out.", fields[NameKind.StorageAccount]),
                new SettingRow(Glyphs2.Code, "Platform script", "Template for the script in Intune.", fields[NameKind.IntuneScript]),
                new SettingRow(Glyphs2.Code, "Group", "Template for the dynamic group of Autopilot devices in Entra ID.", fields[NameKind.EntraGroup]),
                new SettingRow(Glyphs2.Code, "Prefix", "Put before every name made from a template.", prefix),
                new SettingRow(Glyphs2.Code, "Suffix", "Put after every name made from a template.", suffix),
                new SettingRow(Glyphs2.Reset, "Templates", "Put back the templates Custom starts with: the CAF names.", bDefaults),
            };
            foreach (SettingRow r in customRows)
            {
                r.WrapAccessory = true;
                customOnly.Add(r.Accessory);
                l.Add(r);
            }
            previewRow.WrapAccessory = true;
            l.Add(previewRow);
            l.Add(preview);
            refresh();
        }
    }
}
