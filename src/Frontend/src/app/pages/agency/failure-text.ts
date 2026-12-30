// @BR-platform-ui-013
/**
 * Why an order failed, for the agency: without the name of the service that refused, and without "try again later",
 * because an order that has ended can't be tried again. No full stop at the end.
 */
export function failureText(reason: string | null): string {
  const text = (reason ?? '')
    .replace(/^(Agency|Payment): /, '')
    .replace(/\s*Please try again later\.?$/, '')
    .replace(/\.$/, '');
  return text || 'No reason was given';
}
