// Browser WebSockets allow application close codes 3000–4999 and at most
// 123 UTF-8 bytes of reason. Keep diagnostics safe for both API and log output.
export function sessionCloseReason(reason:string):string {
  const encoder=new TextEncoder();let result='';
  for(const char of reason.replace(/[\r\n\t]/g,' ')) {
    if(encoder.encode(result+char).length>123)break;
    result+=char;
  }
  return result;
}

/** Why the server refused the connection (protocol README, Refused connections). */
export type ConnectRefusal='participantConnected'|'sessionFull';
export function connectRefusal(code:number):ConnectRefusal|undefined {
  return code===4003?'participantConnected':code===4004?'sessionFull':undefined;
}

// Failure backoff: 250 ms doubling to 5 s, reset after 10 s of readiness.
// A planned re-bootstrap after a validated whole-profile world replacement is
// not a transport failure: it reconnects at the first step and leaves the
// failure backoff at rest, so repeated save loads never wait out the cap.
export function reconnectSchedule(attempts: number, readyForMs: number | undefined, planned = false): { delay: number; attempts: number } {
  if (planned) return { delay: 250, attempts: 0 };
  const base = readyForMs !== undefined && readyForMs >= 10_000 ? 0 : attempts;
  return { delay: Math.min(5000, 250 * 2 ** Math.min(base, 5)), attempts: base + 1 };
}
