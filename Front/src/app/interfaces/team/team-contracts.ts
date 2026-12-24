import type { CompanyRole, Module } from '../auth';

export type MembershipStatus = 'Active' | 'Inactive';
export type InvitationStatus = 'Pending' | 'Accepted' | 'Expired' | 'Revoked';

export interface TeamRef {
  id: string;
  name: string;
}

export interface Member {
  userId: string;
  fullName: string;
  email: string;
  initials: string;
  role: CompanyRole;
  roleName: string;
  branches: TeamRef[];
  teams: TeamRef[];
  supervisorId: string | null;
  supervisor: string | null;
  jobTitle: string | null;
  status: MembershipStatus;
  lastAccessAt: string | null;
  isOwner: boolean;
  isMe: boolean;
}

export interface WorkTeam {
  id: string;
  name: string;
  branchId: string;
  branch: string;
  supervisorId: string;
  supervisor: string;
  members: TeamRef[];
}

export interface SaveTeam {
  name: string;
  branchId: string;
  supervisorUserId: string;
  memberIds: string[];
}

export interface MemberAssignment {
  branchIds: string[];
  supervisorUserId: string | null;
  jobTitle: string | null;
  teamIds: string[] | null;
}

export interface MemberInvitation {
  id: string;
  email: string;
  fullName: string;
  role: CompanyRole;
  roleName: string;
  branches: string[];
  sentAt: string;
  expiresAt: string;
  status: InvitationStatus;
  invitedBy: string | null;
}

export interface InviteMembers {
  emails: string[];
  fullName: string | null;
  role: CompanyRole;
  branchIds: string[];
  message: string | null;
}

export interface InviteResult {
  sent: string[];
  skipped: string[];
}

export interface TeamSummary {
  active: number;
  inactive: number;
  pendingInvitations: number;
  expiredInvitations: number;
  teams: number;
  branches: number;
  byRole: { name: string; value: number }[];
  byBranch: { name: string; value: number }[];
  acceptedByMonth: { name: string; value: number }[];
}

/** Acciones permitidas por módulo, en el formato del servidor («View, Create, Edit» o «None»). */
export interface RolePermissionRow {
  role: CompanyRole;
  roleName: string;
  modules: Record<Module, string>;
}

export interface TeamOptions {
  quota: { activeUsers: number; pendingInvitations: number; limit: number | null; remaining: number | null;
    state: 'Ok' | 'AtLimit' | 'Grace' | 'GraceEnded'; graceEndsAt: string | null };
  branches: TeamRef[];
  people: TeamRef[];
  teams: TeamRef[];
  roles: { role: CompanyRole; name: string; assignable: boolean }[];
}
