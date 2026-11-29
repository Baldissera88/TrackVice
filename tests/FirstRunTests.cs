namespace TrackVice.Tests
{
    using System.Collections.Generic;

    // The first start leads to Set up a customer; after the first device, What next offers the rest.
    public static class FirstRunTests
    {
        public static void Run()
        {
            T.Check(FirstRun.Show(true, 0, false), "nothing set up: the first-start page");
            T.Check(!FirstRun.Show(true, 1, false), "a customer: the usual welcome");
            T.Check(!FirstRun.Show(true, 0, true), "storage set up: the usual welcome");
            T.Check(!FirstRun.Show(false, 0, false), "no welcome at all, such as on a device that deploys: nothing");
            T.Check(FirstRun.Promise.Length < 200 && FirstRun.Promise.Contains("10 minutes"), "one short promise");

            T.Check(FirstRun.ShowWhatNext(true, true, false, false), "first device: What next shows");
            T.Check(!FirstRun.ShowWhatNext(false, true, false, false), "no device yet: not shown");
            T.Check(!FirstRun.ShowWhatNext(true, true, true, false), "hidden stays hidden");
            T.Check(!FirstRun.ShowWhatNext(true, true, false, true), "another bar goes first");
            T.Check(!FirstRun.ShowWhatNext(true, false, false, false), "a PC that saw devices before this version (not armed): not shown");
            T.Check(FirstRun.Arms(false) && !FirstRun.Arms(true), "only the first device ever seen arms What next");

            List<WhatNextItem> all = FirstRun.Items(true, false);
            T.Eq(4, all.Count, "four things");
            T.Eq(FirstRun.Publish, all[0].Id, "publish first");
            foreach (WhatNextItem i in all) T.Check(i.Title.Length > 0 && i.Title.Length <= 24 && i.Why.Length > 0 && i.Why.Length < 140, "short: " + i.Id);
            List<WhatNextItem> few = FirstRun.Items(false, true);
            T.Check(few.Count == 2 && few[0].Id == FirstRun.Diagnostics && few[1].Id == FirstRun.Report, "no storage and a vault: no publish, no sharing");
        }
    }
}
