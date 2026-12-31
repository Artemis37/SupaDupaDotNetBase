import { Injectable, signal } from '@angular/core';
import { readJson, writeJson } from '../../core/storage';

/**
 * The password of the Lab. Everyone who can load the app can find it in its code, so it only keeps people from walking in by mistake.
 * Identity checks it too, for the admin accounts: it has to be the same as `LabPassword` in the settings of that service.
 */
export const LAB_PASSWORD = 'Password@1';

const STORAGE_KEY = 'supadupa.labUnlocked';

/** Whether the Lab is open in this browser. */
@Injectable({ providedIn: 'root' })
export class LabAccess {
  readonly unlocked = signal(readJson<unknown>(STORAGE_KEY, false) === true);

  /** Opens the Lab if the password is right, and says whether it was. */
  unlock(password: string): boolean {
    if (password !== LAB_PASSWORD) return false;
    this.set(true);
    return true;
  }

  lock(): void {
    this.set(false);
  }

  private set(unlocked: boolean): void {
    this.unlocked.set(unlocked);
    writeJson(STORAGE_KEY, unlocked);
  }
}
