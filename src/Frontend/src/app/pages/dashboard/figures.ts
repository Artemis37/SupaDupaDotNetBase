import { Component, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ApiService, MarketSide, provideApiOfAnyAccount } from '../../core/api.service';
import { Loaded } from './loaded';
import { currentMonth, describePeriod, MONTH_NAMES, months, Period, withYear, years } from './period';
import { Ranking, RankingComponent } from './ranking';

interface Side {
  service: MarketSide;
  heading: string;
  buyers: string;
  sales: Loaded<Ranking>;
  stock: Loaded<Ranking>;
}

// @ADR-dashboard-001
/** The figures for one login. Agencies and manufacturers come from two services, and each card loads and fails by itself. */
@Component({
  selector: 'app-dashboard-figures',
  imports: [FormsModule, RankingComponent],
  providers: [provideApiOfAnyAccount()],
  template: `
    <div class="workspace-main dashboard">
      <section aria-labelledby="dashboard-sales">
        <h2 id="dashboard-sales">Sales</h2>
        <div class="toolbar">
          <label>Year
            <select [ngModel]="period().year" (ngModelChange)="show(withYear($event))">
              <option [ngValue]="null">All time</option>
              @for (year of years; track year) { <option [ngValue]="year">{{ year }}</option> }
            </select>
          </label>
          <label>Month
            <select [ngModel]="period().month" (ngModelChange)="show({ year: period().year, month: $event })" [disabled]="period().year === null">
              <option [ngValue]="null">{{ period().year === null ? 'All months' : 'Whole year' }}</option>
              @for (month of months(); track month) { <option [ngValue]="month">{{ monthNames[month - 1] }}</option> }
            </select>
          </label>
        </div>
        <p class="hint">Months and years follow UTC. A sale around midnight at the end of a month can count for the previous or next one.</p>
        <div class="grid-2">
          @for (side of sides; track side.service) {
            <app-ranking [heading]="side.heading" [note]="'Most vehicles sold to ' + side.buyers + ' · ' + periodName()"
              [figures]="side.sales" empty="No vehicles sold in this period." (retry)="loadSales(side)" />
          }
        </div>
      </section>

      <section aria-labelledby="dashboard-stock">
        <h2 id="dashboard-stock">In stock now</h2>
        <div class="grid-2">
          @for (side of sides; track side.service) {
            <app-ranking [heading]="side.heading" note="Most vehicles in stock, whatever the period above"
              [figures]="side.stock" empty="No vehicles in stock." (retry)="loadStock(side)" />
          }
        </div>
      </section>
    </div>
  `,
})
export class DashboardFigures {
  private readonly api = inject(ApiService);
  private readonly now = new Date();

  protected readonly sides: Side[] = [
    { service: 'agency', heading: 'Agencies', buyers: 'customers', sales: new Loaded(), stock: new Loaded() },
    { service: 'manufacturer', heading: 'Manufacturers', buyers: 'agencies', sales: new Loaded(), stock: new Loaded() },
  ];
  protected readonly years = years(this.now);
  protected readonly monthNames = MONTH_NAMES;
  protected readonly period = signal<Period>(currentMonth(this.now));

  constructor() {
    for (const side of this.sides) {
      this.loadSales(side);
      this.loadStock(side);
    }
  }

  protected months(): number[] {
    return months(this.period().year, this.now);
  }

  protected periodName(): string {
    return describePeriod(this.period());
  }

  protected withYear(year: number | null): Period {
    return withYear(this.period(), year, this.now);
  }

  /** The stock is always today's, so it isn't asked for again. */
  protected show(period: Period): void {
    this.period.set(period);
    for (const side of this.sides) this.loadSales(side);
  }

  protected loadSales(side: Side): void {
    const period = this.period();
    void side.sales.load(async () => {
      const { top, vehiclesSold, salesValue } = await this.api.getMarketSales(side.service, period);
      return {
        companies: top.map((c) => ({ name: c.name, vehicles: c.vehiclesSold, salesValue: c.salesValue })),
        total: { vehicles: vehiclesSold, salesValue },
      };
    });
  }

  // @BR-dashboard-010
  protected loadStock(side: Side): void {
    void side.stock.load(async () => {
      const top = await this.api.getMarketStock(side.service);
      return { companies: top.map((c) => ({ name: c.name, vehicles: c.vehiclesInStock })) };
    });
  }
}
