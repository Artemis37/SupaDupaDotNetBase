import assert from 'node:assert/strict';
import { describe, it } from 'node:test';
import { Loaded } from './loaded.ts';

function byHand<T>() {
  let answer!: (value: T) => void;
  let fail!: (error: unknown) => void;
  const promise = new Promise<T>((resolve, reject) => ((answer = resolve), (fail = reject)));
  return { ask: () => promise, answer, fail };
}

describe('Loaded', () => {
  it('shows nothing old while it asks for something else', async () => {
    const figures = new Loaded<string>();
    await figures.load(async () => 'October');
    const november = byHand<string>();
    const done = figures.load(november.ask);

    assert.deepEqual([figures.value(), figures.loading()], [null, true]);
    november.answer('November');
    await done;
    assert.deepEqual([figures.value(), figures.loading()], ['November', false]);
  });

  it('ignores a late answer to an earlier question', async () => {
    const figures = new Loaded<string>();
    const [october, november] = [byHand<string>(), byHand<string>()];
    const first = figures.load(october.ask);
    const second = figures.load(november.ask);
    november.answer('November');
    await second;
    october.answer('October');
    await first;

    assert.equal(figures.value(), 'November');
  });

  it('ignores a late failure of an earlier question', async () => {
    const figures = new Loaded<string>();
    const [october, november] = [byHand<string>(), byHand<string>()];
    const first = figures.load(october.ask);
    const second = figures.load(november.ask);
    october.fail(new Error('down'));
    await first;

    assert.deepEqual([figures.error(), figures.loading()], [null, true]);
    november.answer('November');
    await second;
  });

  // @BR-dashboard-011
  it('has no value after a failure, and no error after the next success', async () => {
    const figures = new Loaded<string>();
    await figures.load(async () => 'October');
    await figures.load(async () => Promise.reject(new Error('down')));
    assert.equal(figures.value(), null);
    assert.equal((figures.error() as Error).message, 'down');

    await figures.load(async () => 'November');
    assert.deepEqual([figures.value(), figures.error()], ['November', null]);
  });
});
