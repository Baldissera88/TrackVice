namespace TrackVice
{
    using System;
    using System.Collections.Generic;

    // What the phones page reads from. Package A implements it over Microsoft Graph, package B over made-up demo data, package C
    // (the page) only knows this interface.
    public interface IMobileSource
    {
        // All Android and iOS/iPadOS devices of the customer. Never throws for an expected problem: it sets Problems.
        MobileList ReadList();

        // Apps, configuration profiles and compliance of one phone. Never throws for an expected problem: parts that could not be
        // read are listed in MobileDetail.Problems and Partial is true.
        MobileDetail ReadDetail(MobileDevice device);
    }

    public sealed class MobileList
    {
        public List<MobileDevice> Devices = new List<MobileDevice>();
        // One plain sentence per thing that could not be read, for the status card (for example a missing scope).
        public List<string> Problems = new List<string>();
        // True when Microsoft Graph asked to wait and the list is what was read before that.
        public bool Throttled;
        public DateTime WaitUntilUtc;
        // True when only a part of the pages was read (a page cap or a throttle).
        public bool Partial;
        public DateTime ReadUtc;
        // True when the account has no right to read devices (HTTP 403 on the list).
        public bool NoRole;
        // True when the sign-in lacks a needed scope.
        public bool NeedsScope;
        // The HTTP status of the answer that asked for the wait (429, 503 or 504), 0 when none did.
        public int WaitStatus;
        // Intune does not serve this tenant: read again only when the person asks.
        public bool NotForTenant;
        // For Copy details: how many requests the list took, how many devices Graph gave, and Graph's own words of a failure.
        public int Requests, DevicesRead;
        public string Raw;
    }
}
