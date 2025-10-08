import { Injectable, signal, computed } from '@angular/core';

export interface AppState {
  userEmail: string | null;
  ticketId: string | null;
  requestStatus: string | null;
}

const STORAGE_KEY = 'app_state';

@Injectable({ providedIn: 'root' })
export class AppStateService {
  private stateSignal = signal<AppState>(this.loadFromStorage());

  readonly state = this.stateSignal.asReadonly();
  readonly userEmail = computed(() => this.state().userEmail);
  readonly ticketId = computed(() => this.state().ticketId);
  readonly requestStatus = computed(() => this.state().requestStatus);
  readonly hasUserEmail = computed(() => !!this.state().userEmail);

  private loadFromStorage(): AppState {
    try {
      const stored = sessionStorage.getItem(STORAGE_KEY);
      if (stored) {
        return JSON.parse(stored);
      }
    } catch (err) {
      console.warn('Failed to load state from sessionStorage', err);
    }
    return {
      userEmail: null,
      ticketId: null,
      requestStatus: null
    };
  }

  private saveToStorage(state: AppState) {
    try {
      sessionStorage.setItem(STORAGE_KEY, JSON.stringify(state));
    } catch (err) {
      console.warn('Failed to save state to sessionStorage', err);
    }
  }

  setUserEmail(email: string | null) {
    const newState = { ...this.stateSignal(), userEmail: email };
    this.stateSignal.set(newState);
    this.saveToStorage(newState);
  }

  setTicketId(id: string | null) {
    const newState = { ...this.stateSignal(), ticketId: id };
    this.stateSignal.set(newState);
    this.saveToStorage(newState);
  }

  setRequestStatus(status: string | null) {
    const newState = { ...this.stateSignal(), requestStatus: status };
    this.stateSignal.set(newState);
    this.saveToStorage(newState);
  }

  updateState(partial: Partial<AppState>) {
    const newState = { ...this.stateSignal(), ...partial };
    this.stateSignal.set(newState);
    this.saveToStorage(newState);
  }

  clear() {
    const emptyState: AppState = {
      userEmail: null,
      ticketId: null,
      requestStatus: null
    };
    this.stateSignal.set(emptyState);
    try {
      sessionStorage.removeItem(STORAGE_KEY);
    } catch (err) {
      console.warn('Failed to clear sessionStorage', err);
    }
  }
}

