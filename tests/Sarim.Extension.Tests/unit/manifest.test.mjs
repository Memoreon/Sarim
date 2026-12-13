import { test } from 'node:test';
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';

const manifest = JSON.parse(readFileSync(new URL('../../../src/Sarim.Extension/manifest.json', import.meta.url), 'utf8'));

// SEC-017: web pages may only reach the page the DNR rules redirect to. Its CSS, fonts, scripts and icons load from
// the extension's own origin once it is open, so they need not (and must not) be exposed to <all_urls>.
test('only blocked.html is web accessible', () => {
  const exposed = manifest.web_accessible_resources.flatMap((entry) => entry.resources);
  assert.deepEqual(exposed, ['blocked.html']);
});

test('blocked.html stays reachable through the static extension URL the redirect rules use', () => {
  // runtime.getURL() gives the static ID; use_dynamic_url would make that redirect target unreachable.
  for (const entry of manifest.web_accessible_resources) assert.notEqual(entry.use_dynamic_url, true);
});
