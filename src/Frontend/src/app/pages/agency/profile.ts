import { inject, Injectable } from '@angular/core';
import { ApiService } from '../../core/api.service';
import { AgencyDto } from '../../core/models';
import { CompanyProfile } from '../../shared/company-profile';

export interface ProfileForm {
  name: string;
  address: string | null;
}

@Injectable()
export class AgencyProfile extends CompanyProfile<AgencyDto, ProfileForm> {
  private readonly api = inject(ApiService);

  protected get() {
    return this.api.getMyAgency();
  }

  protected create(form: ProfileForm) {
    return this.api.createAgency(form);
  }

  protected update(form: ProfileForm) {
    return this.api.updateAgency(form);
  }

  protected clean(form: ProfileForm): ProfileForm {
    return { name: form.name.trim(), address: form.address?.trim() || null };
  }
}
