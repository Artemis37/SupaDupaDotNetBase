import { Component, inject } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ApiService } from '../../core/api.service';
import { Action } from '../../shared/action';
import { money } from '../../shared/money';
import { StatusComponent } from '../../shared/status';

/** Buys certain vehicles for an agency. The Agency platform buys by variant and quantity instead. */
@Component({
  selector: 'app-lab-import-by-id',
  imports: [FormsModule, StatusComponent],
  templateUrl: './import-by-id.html',
})
export class LabImportById {
  private readonly api = inject(ApiService);

  protected ids = '';
  protected readonly importing = new Action();

  protected async submit(): Promise<void> {
    const vehicleIds = this.ids.match(/\d+/g)?.map(Number) ?? [];
    const bought = await this.importing.run(
      () => this.api.importVehicles({ vehicleIds }),
      (r) => `Bought ${r.vehicles.length} ${r.vehicles.length === 1 ? 'vehicle' : 'vehicles'} from ${r.manufacturerName} for ${money(r.totalAmount)}. Now in the inventory of this agency.`,
    );
    if (bought) this.ids = '';
  }
}
