import assert from 'node:assert/strict';
import { describe, it } from 'node:test';
import { PHONE_PATTERN } from './phone.ts';

// @BR-platform-ui-007
describe('PHONE_PATTERN', () => {
  // How a browser reads the `pattern` of an input.
  const accepts = (text: string) => new RegExp(`^(?:${PHONE_PATTERN})$`, 'v').test(text);

  for (const text of ['+1 555 0100', '(789) 381-8082', '789.381.8082', '(789) 381-8082 x2331', '555-0100 ext. 12', '555-0100 EXT12']) {
    it(`accepts ${text}`, () => assert.ok(accepts(text)));
  }

  for (const text of ['call me', 'x2331', '+', '555-0100 x', '555-0100 x12 x13']) {
    it(`refuses ${text}`, () => assert.ok(!accepts(text)));
  }
});
