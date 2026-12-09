import { Injectable, inject } from '@angular/core';
import { Api } from '../core';
import type { CompanyRole } from '../../interfaces/auth';
import type {
  InviteMembers,
  InviteResult,
  Member,
  MemberAssignment,
  MemberInvitation,
  MembershipStatus,
  RolePermissionRow,
  SaveTeam,
  TeamOptions,
  TeamSummary,
  WorkTeam,
} from '../../interfaces/team';

@Injectable({ providedIn: 'root' })
export class TeamApi {
  private readonly api = inject(Api);

  summary(branchId?: string) {
    return this.api.get<TeamSummary>('/team/summary', { branchId });
  }

  options() {
    return this.api.get<TeamOptions>('/team/options');
  }

  members(status?: MembershipStatus) {
    return this.api.get<Member[]>('/team/members', { status });
  }

  changeRole(userId: string, role: CompanyRole) {
    return this.api.put<void>(`/team/members/${userId}/role`, { role });
  }

  assign(userId: string, body: MemberAssignment) {
    return this.api.put<void>(`/team/members/${userId}/assignment`, body);
  }

  setStatus(userId: string, active: boolean) {
    return this.api.put<void>(`/team/members/${userId}/status`, { active });
  }

  teams() {
    return this.api.get<WorkTeam[]>('/team/teams');
  }

  saveTeam(id: string | null, body: SaveTeam) {
    return id ? this.api.put<string>(`/team/teams/${id}`, body) : this.api.post<string>('/team/teams', body);
  }

  deleteTeam(id: string) {
    return this.api.delete<void>(`/team/teams/${id}`);
  }

  invitations() {
    return this.api.get<MemberInvitation[]>('/team/invitations');
  }

  invite(body: InviteMembers) {
    return this.api.post<InviteResult>('/team/invitations', body);
  }

  resend(id: string) {
    return this.api.post<void>(`/team/invitations/${id}/resend`);
  }

  revoke(id: string) {
    return this.api.post<void>(`/team/invitations/${id}/revoke`);
  }

  roles() {
    return this.api.get<RolePermissionRow[]>('/team/roles');
  }
}
