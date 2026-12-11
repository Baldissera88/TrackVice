namespace TrackVice.Tests
{
    // Every test of TrackVice Live. tests/run.sh live runs only these; --write-golden writes the goldens, --azurite adds
    // the tests against the storage emulator (TV_AZURITE).
    public static class LiveViewTests
    {
        public static void Run()
        {
            LiveViewSasTests.Run();
            LiveViewSettingsTests.Run();
            LiveViewSummaryTests.Run();
            LiveViewAccessTests.Run();
            LiveViewAgentTests.Run();
            LiveViewPageTests.Run();
            LiveViewCheckTests.Run();
            if (System.Environment.GetEnvironmentVariable("TV_AZURITE") != null) LiveViewAzuriteTests.Run();
        }
    }
}
