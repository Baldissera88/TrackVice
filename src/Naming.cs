namespace TrackVice
{
    using System;
    using System.Collections.Generic;

    // The things Set up a customer names.
    public enum NameKind { ResourceGroup, StorageAccount, Container, IntuneScript, EntraGroup, Remediation, SccmPackage, KeyVaultSecret }

    // What a name is made from.
    public sealed class NamingContext
    {
        public string Customer;
        public string Region;
        public string Environment;
        // The customer is the organization of the person setting up.
        public bool OwnOrganization;
    }

    // The naming style: "caf", "classic" or "custom", with the templates of "custom".
    public sealed class NamingPattern
    {
        public string Style;
        public string Prefix, Suffix;
        public Dictionary<NameKind, string> Templates = new Dictionary<NameKind, string>();

        public static NamingPattern Load() { return new NamingPattern(); }
        public void Save() { }
    }

    public static class Naming
    {
        public static string Suggest(NameKind kind, NamingContext ctx, NamingPattern p) { return ""; }
        public static string Problem(NameKind kind, string name) { return null; }
        public static string Normalize(NameKind kind, string raw) { return raw ?? ""; }
        public static List<string> Alternatives(NameKind kind, NamingContext ctx, NamingPattern p, int n) { return new List<string>(); }
    }

    public enum NameState { Free, Exists, Taken, Unknown }

    // The answer of an availability check. Exists: there is one with this name that TrackVice can use (a resource group).
    // Taken: the name cannot be used for a new one.
    public sealed class NameCheck
    {
        public NameState State;
        public string Reason;
    }

    // Whether a name is free: storage accounts in all of Azure, resource groups in the subscription, scripts and groups in the tenant.
    public interface INameAvailability
    {
        NameCheck Check(NameKind kind, string name);
    }
}
