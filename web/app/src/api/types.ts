// Shapes of the API (src/DeliveryTracker.Api/Contracts.cs). Days are "yyyy-MM-dd".

export interface Settings {
  companyName: string;
  currencyCode: string;
  currencySymbol: string;
  defaultDeliveryFee: number;
  timeZone: string;
}

export interface Me {
  id: string;
  userName: string;
  fullName: string;
  isAdmin: boolean;
  today: string;
  settings: Settings;
}

export interface SetupStatus {
  needsSetup: boolean;
  needsSetupKey: boolean;
  setupDisabled: boolean;
}

export interface Problem {
  title?: string;
  status?: number;
  detail?: string;
}
