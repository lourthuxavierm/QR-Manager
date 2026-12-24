export type CsvValue = string | number | boolean | Date | null | undefined;

/** One CSV cell: quoted when needed, and prefixed so spreadsheets never run it as a formula. */
export function toCsvCell(value: CsvValue): string {
  if (value == null) return '';
  let text = value instanceof Date ? value.toISOString() : String(value);
  if (/^[=+\-@\t\r]/.test(text)) text = `'${text}`;
  return /[",\r\n]/.test(text) ? `"${text.replace(/"/g, '""')}"` : text;
}

export function toCsv(headers: string[], rows: CsvValue[][]): string {
  return [headers, ...rows].map((row) => row.map(toCsvCell).join(',')).join('\r\n');
}

/** Saves CSV text as a file. The BOM makes Excel read UTF-8 (names in Arabic, Tamil …) correctly. */
export function downloadCsv(fileName: string, csv: string) {
  const blob = new Blob(['', csv], { type: 'text/csv;charset=utf-8' });
  const url = URL.createObjectURL(blob);
  const link = document.createElement('a');
  link.href = url;
  link.download = fileName.toLowerCase().endsWith('.csv') ? fileName : `${fileName}.csv`;
  document.body.appendChild(link);
  link.click();
  link.remove();
  URL.revokeObjectURL(url);
}
