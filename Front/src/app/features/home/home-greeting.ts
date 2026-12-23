export function homeGreeting(now: Date, timeZone: string, fullName?: string): string {
  const hour = Number(new Intl.DateTimeFormat('en', { hour: 'numeric', hourCycle: 'h23', timeZone }).format(now));
  const salutation = hour < 12 ? 'Buenos días' : hour < 19 ? 'Buenas tardes' : 'Buenas noches';
  const first = fullName?.trim().split(/\s+/)[0];
  return first ? `${salutation}, ${first}` : salutation;
}
