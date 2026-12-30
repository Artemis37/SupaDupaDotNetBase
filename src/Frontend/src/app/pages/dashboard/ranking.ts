import { CurrencyPipe, DecimalPipe } from '@angular/common';
import { Component, computed, input, output } from '@angular/core';
import { ApiError } from '../../core/api.service';
import { Loaded } from './loaded';

/** The companies of one card, best first. Sales have a value and totals, stock hasn't. */
export interface Ranking {
  companies: { name: string; vehicles: number; salesValue?: number }[];
  total?: { vehicles: number; salesValue: number };
}

/** The leading agencies or manufacturers in a card, with what all of them sold when that is known. */
@Component({
  selector: 'app-ranking',
  imports: [CurrencyPipe, DecimalPipe],
  host: { class: 'card ranking', '[attr.aria-busy]': 'figures().loading()' },
  template: `
    <h3 class="ranking-title">{{ heading() }}</h3>
    <p class="muted small">{{ note() }}</p>
    @if (figures().value(); as ranking) {
      @if (ranking.total; as total) {
        <dl class="totals">
          <div><dt>Vehicles sold</dt><dd>{{ total.vehicles | number }}</dd></div>
          <div><dt>Sales value</dt><dd>{{ total.salesValue | currency: 'USD' : 'symbol' : '1.0-0' }}</dd></div>
        </dl>
      }
      @if (ranking.companies.length > 0) {
        <table>
          <caption class="sr-only">{{ heading() }}: {{ note() }}</caption>
          <thead>
            <tr>
              <th scope="col"><span class="sr-only">Rank</span></th>
              <th scope="col">Name</th>
              <th scope="col" class="num">Vehicles</th>
              @if (ranking.total) { <th scope="col" class="num">Sales value</th> }
            </tr>
          </thead>
          <tbody>
            @for (company of ranking.companies; track $index) {
              <tr>
                <td class="num muted">{{ $index + 1 }}</td>
                <td class="ranking-name">
                  {{ company.name }}
                  <span class="ranking-bar" [style.width.%]="(100 * company.vehicles) / most()"></span>
                </td>
                <td class="num">{{ company.vehicles | number }}</td>
                @if (ranking.total) { <td class="num">{{ company.salesValue | currency: 'USD' : 'symbol' : '1.0-0' }}</td> }
              </tr>
            }
          </tbody>
        </table>
      } @else {
        <div class="empty"><p>{{ empty() }}</p></div>
      }
    } @else if (error(); as message) {
      <!-- @BR-dashboard-011 -->
      <div class="alert alert-error list-error" role="alert">
        <span>These figures are unavailable. {{ message }}</span>
        <button type="button" class="btn-secondary btn-small" (click)="retry.emit()">Try again</button>
      </div>
    } @else {
      <div class="empty" role="status"><p>Loading…</p></div>
    }
  `,
})
export class RankingComponent {
  readonly heading = input.required<string>();
  readonly note = input.required<string>();
  readonly empty = input.required<string>();
  readonly figures = input.required<Loaded<Ranking>>();
  readonly retry = output<void>();

  protected readonly most = computed(() => this.figures().value()?.companies[0]?.vehicles ?? 0);
  protected readonly error = computed(() => {
    const error = this.figures().error();
    return error === null ? null : ApiError.from(error).message;
  });
}
