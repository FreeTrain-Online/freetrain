// Session roster display. Configured access keys name their participant (e.g. "operator-1");
// anonymous loopback joins are "local-<guid>", shown by a short, stable suffix instead.
export function participantLabel(participantId: string, localTemplate: string): string {
  const local = /^local-([0-9a-f]{4})[0-9a-f]*$/i.exec(participantId);
  return local ? localTemplate.replace('{id}', local[1].toUpperCase()) : participantId;
}
