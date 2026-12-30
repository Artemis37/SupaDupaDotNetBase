import assert from 'node:assert/strict';
import { afterEach, beforeEach, describe, it, mock } from 'node:test';
import { Polled } from './polled.ts';

const EVERY_MS = 1000;
const page = { hidden: false };

/** Something polled whose answers are given by hand, in any order. */
function manual() {
  const calls: { answer: (value: string) => void; fail: (error: unknown) => void }[] = [];
  let destroy = () => {};
  const polled = new Polled<string>(
    () => new Promise((answer, fail) => calls.push({ answer, fail })),
    EVERY_MS,
    { onDestroy: (callback) => ((destroy = callback), () => {}) },
  );
  return { polled, calls, destroy: () => destroy() };
}

const settled = () => new Promise((resolve) => setImmediate(resolve));

// @ADR-platform-ui-007
describe('Polled', () => {
  beforeEach(() => {
    page.hidden = false;
    Object.assign(globalThis, { document: page });
    mock.timers.enable({ apis: ['setInterval'] });
  });
  afterEach(() => mock.timers.reset());

  it('asks at once, and again after a while', async () => {
    const { polled, calls } = manual();
    assert.equal(calls.length, 1);
    calls[0].answer('first');
    await settled();
    assert.equal(polled.value(), 'first');

    mock.timers.tick(EVERY_MS);
    assert.equal(calls.length, 2);
    calls[1].answer('second');
    await settled();
    assert.equal(polled.value(), 'second');
  });

  it('waits for an answer before it asks again', () => {
    const { calls } = manual();
    mock.timers.tick(EVERY_MS * 3);
    assert.equal(calls.length, 1);
  });

  it('asks nothing while the browser window is hidden', async () => {
    const { calls } = manual();
    calls[0].answer('first');
    await settled();
    page.hidden = true;
    mock.timers.tick(EVERY_MS * 3);
    assert.equal(calls.length, 1);

    page.hidden = false;
    mock.timers.tick(EVERY_MS);
    assert.equal(calls.length, 2);
  });

  it('stops when its section is left', async () => {
    const { calls, destroy } = manual();
    calls[0].answer('first');
    await settled();
    destroy();
    mock.timers.tick(EVERY_MS * 3);
    assert.equal(calls.length, 1);
  });

  it('never replaces a newer answer by an older one', async () => {
    const { polled, calls } = manual();
    void polled.refresh();
    calls[1].answer('new');
    await settled();
    calls[0].answer('old');
    await settled();
    assert.equal(polled.value(), 'new');
  });

  it('keeps the last answer and the error until a call works again', async () => {
    const { polled, calls } = manual();
    calls[0].answer('first');
    await settled();
    mock.timers.tick(EVERY_MS);
    calls[1].fail('down');
    await settled();
    assert.equal(polled.value(), 'first');
    assert.equal(polled.error(), 'down');

    mock.timers.tick(EVERY_MS);
    assert.equal(polled.error(), 'down'); // no flicker while asking
    calls[2].answer('back');
    await settled();
    assert.equal(polled.error(), null);
    assert.equal(polled.value(), 'back');
  });
});
