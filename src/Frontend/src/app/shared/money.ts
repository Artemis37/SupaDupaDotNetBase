import { formatCurrency } from '@angular/common';

/** An amount inside a sentence. Templates use the currency pipe, which writes it the same way. */
export function money(amount: number): string {
  return formatCurrency(amount, 'en-US', '$');
}
