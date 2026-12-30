import assert from 'node:assert/strict';
import { describe, it } from 'node:test';
import { redact } from './redact.ts';

describe('redact', () => {
  it('hides the password of a login, and nothing else', () => {
    assert.deepEqual(redact({ username: 'mai', password: 'Password@1' }), { username: 'mai', password: '•••' });
  });

  it('hides a token inside an answer', () => {
    assert.deepEqual(redact({ success: true, data: { token: 'eyJ', role: 'Agency' } }), { success: true, data: { token: '•••', role: 'Agency' } });
  });

  it('reads lists, and leaves text and missing bodies as they are', () => {
    assert.deepEqual(redact([{ id: 1 }, { password: 'x' }]), [{ id: 1 }, { password: '•••' }]);
    assert.equal(redact('Bad gateway'), 'Bad gateway');
    assert.equal(redact(null), null);
    assert.equal(redact(undefined), undefined);
  });
});
