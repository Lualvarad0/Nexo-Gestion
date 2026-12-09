export interface ProfileMembership {
  companyId: string;
  company: string;
  role: string;
  branches: string[];
  current: boolean;
}

export interface ProfileSession {
  id: string;
  device: string;
  ipAddress: string | null;
  startedAt: string;
  lastActiveAt: string;
  current: boolean;
}

export interface Profile {
  photo?: string | null;
  signature?: string | null;
  whatsAppVerified?: boolean;
  id: string;
  fullName: string;
  email: string;
  initials: string;
  idNumber: string | null;
  phone: string | null;
  jobTitle: string | null;
  city: string | null;
  birthDate: string | null;
  emailNotifications: boolean;
  twoFactorEnabled: boolean;
  isPlatformAdmin: boolean;
  createdAt: string;
  lastLoginAt: string | null;
  memberships: ProfileMembership[];
  sessions: ProfileSession[];
}

export interface UpdateProfile {
  fullName: string;
  city: string | null;
  birthDate: string | null;
  emailNotifications: boolean;
}

export interface ChangePassword {
  currentPassword: string;
  newPassword: string;
}

export type ProfileEvent = 'visit' | 'order' | 'quote' | 'support' | 'tool' | 'kit' | 'summary';
export type ProfileChannel = 'inApp' | 'email' | 'whatsApp';
export interface ProfileNotificationOptions {
  channels: Record<ProfileEvent, Record<ProfileChannel, boolean>>;
  quiet: boolean;
  start: string;
  end: string;
}
