# TrackVice Live page: developer notes

The live view page is one self-contained file, `TrackVice.live.html`, built from `src/`.

| Path | What |
|---|---|
| `src/index.html` | Head in the order of ARCHITECTURE.md 9.3, with `{{CSP}}`, `{{VERSION}}`, `/*CSS*/`, `/*JS*/` |
| `src/css/*.css` | tokens, components, layout (responsive and wall mode), states |
| `src/js/*.js` | guard, contract, strings, util, sanitize, fragment, net, model, xml, ring, device, customer, states, a11y, main; concatenated into one IIFE |
| `build.mjs` | `node live/build.mjs` writes the page (deterministic, CSP hashes); `--check` fails when the committed file is stale |
| `contract/` | `contract.json`, `summary.schema.json`, `fragments.json`, `vectors.json` (shared with the C# side) |
| `fixtures/` | summaries (valid and `hostile-*`) and List Blobs answers |
| `tests/` | `run.sh` (all tests), `unit/`, `e2e/`, `fakeblob.mjs`, `shots.mjs` (review screenshots), `tools/` (fixture and corpus generators) |

Commands:

```sh
node live/build.mjs                       # build the page
sh live/tests/run.sh                      # build check, unit tests, Chromium page tests
node live/tests/shots.mjs <outdir>        # screenshots of every view and state
node live/tests/tools/gen-fixtures.mjs    # regenerate fixtures
node live/tests/tools/gen-contract.mjs    # regenerate contract/fragments.json
```

Rules the build and tests enforce: no `innerHTML` or other HTML sinks, no storage APIs, no URLs, text-only rendering,
same-origin requests only, the fragment never leaves the page.
