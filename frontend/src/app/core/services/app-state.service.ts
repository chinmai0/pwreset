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
        const parsed = JSON.parse(stored);
        // Validate that the loaded state has the expected structure
        if (this.isValidState(parsed)) {
          return parsed;
        } else {
          console.warn('Invalid state structure in sessionStorage, resetting to default');
        }
      }
    } catch (err) {
      console.warn('Failed to load state from sessionStorage', err);
    }
    return this.getDefaultState();
  }

  private isValidState(state: any): state is AppState {
    return (
      state !== null &&
      typeof state === 'object' &&
      (state.userEmail === null || typeof state.userEmail === 'string') &&
      (state.ticketId === null || typeof state.ticketId === 'string') &&
      (state.requestStatus === null || typeof state.requestStatus === 'string')
    );
  }

  private getDefaultState(): AppState {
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
    const emptyState = this.getDefaultState();
    this.stateSignal.set(emptyState);
    try {
      sessionStorage.removeItem(STORAGE_KEY);
    } catch (err) {
      console.warn('Failed to clear sessionStorage', err);
    }
  }
}

