import { Injectable, inject } from '@angular/core';
import { Api } from '../../../api/core';

export interface EmailContent {
  senderName: string; replyTo: string; subject: string; preview: string; title: string; body: string; button: string; details: string[];
  lifetimeDays: number | null; remindAfterThreeDays: boolean; remindBeforeExpiry: boolean; notifyExpiry: boolean; footer: string;
}
export interface EmailVersion { version: number; authorName: string; createdAt: string; summary: string; content: EmailContent }
export interface EmailTemplate {
  key: string; group: string; name: string; when: string; inUse: boolean; invites: boolean; hasLifetime: boolean; hasExpiryNotice: boolean; variables: string[];
  box: { key: string; label: string }[]; edited: boolean; current: EmailVersion;
  metrics: { sent: number; delivered: number; opened: number; clicked: number | null; activated: number | null };
}
export interface EmailServer {
  production: boolean; test: boolean; mode: string; host: string; port: number; security: string; fromAddress: string; fromName: string; authenticated: boolean; myEmail: string | null;
}
export interface EmailTemplates { server: EmailServer; metricDays: number; samples: string[]; templates: EmailTemplate[] }
export interface EmailIssue { level: 'ok' | 'warning' | 'error'; text: string; field: string | null }
/** `subject`, `preview` y `html` llegan ya escapados por el mismo motor que envía el correo. */
export interface EmailPreview { from: string; subject: string; preview: string; html: string; subjectLength: number; previewLength: number; issues: EmailIssue[] }

@Injectable({ providedIn: 'root' })
export class EmailTemplatesApi {
  private readonly api = inject(Api);
  private readonly url = '/platform/email-templates';

  list = () => this.api.get<EmailTemplates>(this.url);
  versions = (key: string) => this.api.get<EmailVersion[]>(`${this.url}/${key}/versions`);
  preview = (key: string, content: EmailContent, sample: number, highlight: boolean) =>
    this.api.post<EmailPreview>(`${this.url}/${key}/preview`, { content, sample, highlight });
  save = (key: string, content: EmailContent, version: number) => this.api.put<EmailVersion>(`${this.url}/${key}`, { content, version });
  restore = (key: string, number: number, version: number) => this.api.post<EmailVersion>(`${this.url}/${key}/versions/${number}/restore`, { version });
  test = (key: string, content: EmailContent, sample: number, to: string) => this.api.post<void>(`${this.url}/${key}/test`, { content, sample, to });
}
