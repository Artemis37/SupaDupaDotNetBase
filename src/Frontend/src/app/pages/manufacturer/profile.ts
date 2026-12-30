import { inject, Injectable } from '@angular/core';
import { ApiService } from '../../core/api.service';
import { ManufacturerDto } from '../../core/models';
import { CompanyProfile } from '../../shared/company-profile';

export interface ProfileForm {
  name: string;
  country: string | null;
}

@Injectable()
export class ManufacturerProfile extends CompanyProfile<ManufacturerDto, ProfileForm> {
  private readonly api = inject(ApiService);

  protected get() {
    return this.api.getMyManufacturer();
  }

  protected create(form: ProfileForm) {
    return this.api.createManufacturer(form);
  }

  protected update(form: ProfileForm) {
    return this.api.updateManufacturer(form);
  }

  protected clean(form: ProfileForm): ProfileForm {
    return { name: form.name.trim(), country: form.country?.trim() || null };
  }
}
