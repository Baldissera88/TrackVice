namespace TrackVice.Tests
{
    using System;

    // Which set of expected apps the device is shown with: its own list, then Graph, then (as a hint) earlier deployments.
    public static class V305SourceTests
    {
        static ExpectedSet Set(string source, params string[] names)
        {
            ExpectedSet s = new ExpectedSet();
            s.Source = source;
            foreach (string n in names) s.Apps.Add(new ExpectedApp { Name = n });
            return s;
        }

        public static void Run()
        {
            ExpectedSet dev = Set(ExpectedSources.Device, "Contoso Notes");
            ExpectedSet gr = Set(ExpectedSources.Intune, "Contoso Notes", "Update OS");
            ExpectedSet hist = Set(ExpectedSources.History, "Update OS");

            T.Check(ExpectedChoice.Pick(dev, gr, hist, true, true) == dev, "source: the device's own list comes first");
            T.Check(ExpectedChoice.Pick(dev, null, null, true, true) == dev, "source: the device's list needs no Graph");
            T.Check(ExpectedChoice.Pick(dev, gr, hist, false, false) == dev, "source: the device's list does not depend on the switches");
            T.Check(ExpectedChoice.Pick(Set(ExpectedSources.Device), gr, hist, true, true).Apps.Count == 0, "source: a device list with nothing required stays the choice, so Graph cannot add apps");
            T.Check(ExpectedChoice.Pick(null, gr, hist, true, true) == gr, "source: Graph comes second");
            T.Check(ExpectedChoice.Pick(null, gr, hist, false, true) == hist, "source: Graph switched off leaves the earlier deployments");
            T.Check(ExpectedChoice.Pick(null, null, hist, true, true) == hist, "source: no Graph set leaves the earlier deployments");
            T.Check(ExpectedChoice.Pick(null, gr, hist, false, false) == null, "source: both switched off is none");
            T.Check(ExpectedChoice.Pick(null, null, null, true, true) == null, "source: nothing at all is none");

            // The device only needs Graph while it has no list, or lacks names.
            Session none = V305Data.OldAgent();
            T.Check(ExpectedChoice.GraphNeeded(none, null), "source: a device without a list asks Graph");
            Session known = V305Data.UserCase();
            if (DeviceApps.Known(known))
            {
                T.Check(!ExpectedChoice.GraphNeeded(known, dev), "source: a device with a named list does not ask Graph");
                ExpectedSet unnamed = Set(ExpectedSources.Device, "");
                T.Check(ExpectedChoice.GraphNeeded(known, unnamed), "source: a device list with a missing name asks Graph for names");
            }
            else Console.WriteLine("V305Source: Graph-need checks for a known device skipped (needs Package A)");
        }
    }
}
