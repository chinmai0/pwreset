export interface User {
  email: string;
  supervisorEmail: string;
  secondaryEmail: string;
  displayName?: string;
}

export interface UserValidationResult {
  ok: boolean;
  user?: User;
  message?: string;
}

