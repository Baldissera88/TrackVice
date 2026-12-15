namespace TrackVice
{
    using System;
    using System.Collections.Generic;

    // One value under HKLM\SOFTWARE\Policies\TrackVice that TrackVice reads, and the setting it fixes.
    public sealed class PolicyDef
    {
        // The registry value, which is also the policy name in the ADMX.
        public string Name;
        // The ID of the setting in SettingsCatalog that the policy fixes.
        public string Setting;
        // REG_DWORD or REG_SZ, as the ADMX writes it.
        public string Kind;
        // The values the ADMX can write.
        public string[] Values;
        // The first version that reads it, such as 2.3.
        public string Since;
    }

    // A setting the administrators have fixed: the policy and the value TrackVice uses, as Settings shows it.
    public sealed class PolicyLock
    {
        public PolicyDef Policy;
        public string Value;
    }

    // Every policy TrackVice reads, in one list, so Settings can show what is fixed and a test can hold the ADMX to it.
    public static class SettingsPolicy
    {
        public const string Key = UpdateGate.PolicyKey;
        // The key as the ADMX writes it, under HKLM.
        public const string AdmxKey = @"Software\Policies\TrackVice";

        public static readonly PolicyDef[] All =
        {
            Def(UpdateGate.PolicyValue, "updatecheck", "REG_DWORD", "2.0", "1", "0"),
            Def(RefreshModes.PolicyValue, "refresh", "REG_SZ", "2.2", "Automatic", "Fast", "BatterySaver"),
            Def(SignInMethod.PolicyValue, "signinmethod", "REG_SZ", "2.3", SignInMethod.Browser, SignInMethod.DeviceCode),
            Def(UsageData.PolicyValue, "usagedata", "REG_DWORD", "2.5", "1", "0"),
            Def(LayoutChoice.PolicyValue, "layout", "REG_SZ", "3.0", "Classic", "New"),
        };

        static PolicyDef Def(string name, string setting, string kind, string since, params string[] values)
        {
            PolicyDef p = new PolicyDef();
            p.Name = name;
            p.Setting = setting;
            p.Kind = kind;
            p.Since = since;
            p.Values = values;
            return p;
        }

        public static PolicyDef Named(string name)
        {
            foreach (PolicyDef p in All) if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) return p;
            return null;
        }

        public static PolicyDef For(string settingId)
        {
            foreach (PolicyDef p in All) if (p.Setting == settingId) return p;
            return null;
        }

        // The lock on a setting, or null when no policy fixes it. Each policy is read by the same code that uses it,
        // so Settings never says a setting is fixed when the feature itself would not follow the policy.
        public static PolicyLock Lock(string settingId, IRegSource reg)
        {
            PolicyDef p = For(settingId);
            if (p == null || reg == null) return null;
            string value = null;
            try
            {
                switch (p.Setting)
                {
                    case "updatecheck":
                        if (UpdateGate.BlockedByPolicy(reg)) value = "Off";
                        break;
                    case "refresh":
                        RefreshMode? m = RefreshModes.ParsePolicy(reg.Get(Key, p.Name));
                        if (m.HasValue) value = RefreshModes.Names[(int)m.Value];
                        break;
                    case "signinmethod":
                        string s = SignInMethod.FromPolicy(reg);
                        if (s != null) value = s == SignInMethod.DeviceCode ? "A code" : "Browser";
                        break;
                    case "usagedata":
                        if (new UsageData(new MemorySettingStore(), reg, null, null).PolicyOff) value = "Off";
                        break;
                    case "layout":
                        string lay = LayoutChoice.FromPolicy(reg);
                        if (lay != null) value = lay == LayoutChoice.New ? "New" : "Classic";
                        break;
                }
            }
            catch (Exception) { value = null; }
            if (value == null) return null;
            PolicyLock l = new PolicyLock();
            l.Policy = p;
            l.Value = value;
            return l;
        }

        // Every setting that a policy fixes now.
        public static List<PolicyLock> Locks(IRegSource reg)
        {
            List<PolicyLock> l = new List<PolicyLock>();
            foreach (PolicyDef p in All)
            {
                PolicyLock k = Lock(p.Setting, reg);
                if (k != null) l.Add(k);
            }
            return l;
        }

        // The line a locked setting shows before its description.
        public static string Text(PolicyLock l)
        {
            if (l == null) return null;
            return "Locked: your organization has set it to " + l.Value + " with the policy " + l.Policy.Name + ".";
        }
    }
}
