# Fixtures for the Mobile page (3.1.0)

These files are SYNTHETIC. They were written by hand from Microsoft's documented Graph shapes, with made-up Contoso, Fabrikam and Northwind data. No tenant was asked. They are not captured answers.

They only test that the parsers do what the code says. They do not prove that Intune answers this way. The endpoints and columns marked "to verify" in the plan (the report names, the report columns, the Android Enterprise enrolment values, `enrollmentProfileName`, the setting states) must be checked on a test tenant, and these files replaced with captured answers (names masked) before anyone relies on them.

| File | Shape |
|---|---|
| devices-page1.json, devices-page2.json | managedDevices list, two pages |
| devices-odd.json | unknown values, a Windows device, no id, entries that are not objects |
| compliance-states.json, compliance-settings.json | deviceCompliancePolicyStates and one policy's settingStates |
| config-states.json, config-settings.json | deviceConfigurationStates and one profile's settingStates |
| report-config.json | configuration policies report of one device, with numbers for the status |
| app-intent-state.json | users/{id}/mobileAppIntentAndStates/{device id}: the apps of one phone, in the documented shape (no error codes) |
| app-intent-states.json | users/{id}/mobileAppIntentAndStates, the list: two phones of one user |
| error-403.json | an error body |
