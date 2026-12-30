import assert from 'node:assert/strict';
import { describe, it } from 'node:test';
import type { PagedResult } from '../core/models';
import { PagedList } from './paged-list.ts';

type Filter = { searchText: string; status: string | null };
type Query = Filter & { pageNumber: number; pageSize: number };

const page = (items: string[], pageNumber = 1, totalPages = 1): PagedResult<string> => ({
  items,
  pageNumber,
  totalPages,
  pageSize: 10,
  totalCount: items.length,
});

/** A list whose answers are given by hand, in any order. */
function manualList() {
  const calls: { query: Query; answer: (p: PagedResult<string>) => void; fail: (e: unknown) => void }[] = [];
  const list = new PagedList<string, Filter>(
    (query) => new Promise((answer, fail) => calls.push({ query, answer, fail })),
    { searchText: '', status: null },
  );
  return { list, calls };
}

// @ADR-platform-ui-007
describe('PagedList', () => {
  it('asks for a page with the filter', async () => {
    const { list, calls } = manualList();
    const done = list.go(2);

    assert.equal(list.loading(), true);
    assert.deepEqual(calls[0].query, { searchText: '', status: null, pageNumber: 2, pageSize: 10 });
    calls[0].answer(page(['a'], 2, 2));
    await done;

    assert.deepEqual(list.page()?.items, ['a']);
    assert.equal(list.loading(), false);
  });

  it('never shows a slow older answer over a newer one', async () => {
    const { list, calls } = manualList();
    const first = list.go(1);
    const second = list.go(2);

    calls[1].answer(page(['new'], 2, 2));
    await second;
    calls[0].answer(page(['old'], 1, 2));
    await first;

    assert.deepEqual(list.page()?.items, ['new']);
  });

  it('is still loading, without the old rows, when only the older answer is back', async () => {
    const { list, calls } = manualList();
    const first = list.go(1);
    const second = list.go(2);

    calls[0].answer(page(['old'], 1, 2));
    await first;
    assert.equal(list.page(), null);
    assert.equal(list.loading(), true);

    calls[1].answer(page(['new'], 2, 2));
    await second;
    assert.equal(list.loading(), false);
  });

  it('ignores a slow older failure', async () => {
    const { list, calls } = manualList();
    const first = list.go(1);
    const second = list.go(1);

    calls[1].answer(page(['new']));
    await second;
    calls[0].fail(new Error('late'));
    await first;

    assert.equal(list.error(), null);
    assert.deepEqual(list.page()?.items, ['new']);
  });

  it('starts at page 1 for a new filter and keeps the rest of the filter', async () => {
    const { list, calls } = manualList();
    const third = list.go(3);
    calls[0].answer(page(['a'], 3, 3));
    await third;

    const filtered = list.setFilter({ status: 'Sold' });
    assert.deepEqual(calls[1].query, { searchText: '', status: 'Sold', pageNumber: 1, pageSize: 10 });
    assert.deepEqual(list.filter(), { searchText: '', status: 'Sold' });
    calls[1].answer(page(['b']));
    await filtered;
  });

  it('reloads the page it is on', async () => {
    const { list, calls } = manualList();
    const second = list.go(2);
    calls[0].answer(page(['a'], 2, 2));
    await second;

    const reloaded = list.reload();
    assert.equal(calls[1].query.pageNumber, 2);
    calls[1].answer(page(['b'], 2, 2));
    await reloaded;
    assert.deepEqual(list.page()?.items, ['b']);
  });

  it('goes one page back when the last page has become empty', async () => {
    const asked: number[] = [];
    const answers: Record<number, PagedResult<string>> = { 3: page([], 3, 2), 2: page(['a'], 2, 2) };
    const list = new PagedList<string, object>(async (query) => {
      asked.push(query.pageNumber);
      return answers[query.pageNumber];
    }, {});

    await list.go(3);

    assert.deepEqual(asked, [3, 2]);
    assert.equal(list.page()?.pageNumber, 2);
    assert.equal(list.loading(), false);
  });

  it('shows an empty first page as it is', async () => {
    let calls = 0;
    const list = new PagedList<string, object>(async () => (calls++, page([], 1, 0)), {});

    await list.go(1);

    assert.equal(calls, 1);
    assert.deepEqual(list.page()?.items, []);
  });

  it('keeps the old rows after a failure, and a success clears the error', async () => {
    const { list, calls } = manualList();
    const first = list.go(1);
    calls[0].answer(page(['a'], 1, 2));
    await first;

    const failed = list.go(2);
    const reason = new Error('no answer');
    calls[1].fail(reason);
    await failed;
    assert.equal(list.error(), reason);
    assert.equal(list.loading(), false);
    assert.deepEqual(list.page()?.items, ['a']);

    const again = list.reload();
    assert.equal(calls[2].query.pageNumber, 2);
    calls[2].answer(page(['b'], 2, 2));
    await again;
    assert.equal(list.error(), null);
    assert.deepEqual(list.page()?.items, ['b']);
  });
});
