/** Puts the focus back on `opener`, or on the page when `opener` is gone, unless the user already moved on. */
export function returnFocus(opener: Element | null): void {
  const current = document.activeElement;
  if (current && current !== document.body && current.isConnected) return;
  const target = opener instanceof HTMLElement && opener.isConnected && opener !== document.body ? opener : document.querySelector('main');
  target?.focus({ preventScroll: target.tagName === 'MAIN' });
}
