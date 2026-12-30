import assert from 'node:assert/strict';
import { describe, it } from 'node:test';
import { failureText } from './failure-text.ts';

// @BR-platform-ui-013
describe('failureText', () => {
  it('keeps a plain reason', () => {
    assert.equal(failureText('Payment declined'), 'Payment declined');
  });

  it('leaves out the service that refused', () => {
    assert.equal(failureText('Agency: Vehicle is not in stock'), 'Vehicle is not in stock');
  });

  it('does not suggest trying again, because the order has ended', () => {
    assert.equal(failureText('Payment service is unavailable. Please try again later.'), 'Payment service is unavailable');
  });

  it('says so when there is no reason', () => {
    assert.equal(failureText(null), 'No reason was given');
  });
});
