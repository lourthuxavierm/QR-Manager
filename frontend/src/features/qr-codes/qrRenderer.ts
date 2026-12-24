import QRCode from 'qrcode';
import type { QrDesign } from './types';

/**
 * Draws the same SVG as the API's QrRenderer.cs: change both together. All sizes are in modules, and the quiet zone is
 * always 4 modules.
 */
const QUIET = 4;
const LOGO_SHARE = 0.22;

export type Matrix = boolean[][];

interface Shape {
  x: number;
  y: number;
  size: number;
  radius: number;
  color: string;
}

/** Level H (30%) when a logo covers part of the symbol, otherwise M. */
export function encodeMatrix(text: string, hasLogo: boolean): Matrix {
  const { modules } = QRCode.create(text, { errorCorrectionLevel: hasLogo ? 'H' : 'M' });
  return Array.from({ length: modules.size }, (_, row) => Array.from({ length: modules.size }, (_, col) => !!modules.get(row, col)));
}

function logoArea(n: number) {
  let side = Math.round(n * LOGO_SHARE);
  if (side % 2 === 0) side -= 1;
  return { start: (n - side) / 2, side };
}

function shapes(matrix: Matrix, design: QrDesign): Shape[] {
  const n = matrix.length;
  const logo = design.logo ? logoArea(n) : null;
  const color = design.foregroundColor;
  const result: Shape[] = [];
  matrix.forEach((cells, row) => cells.forEach((dark, col) => {
    const inEye = (row < 7 && (col < 7 || col >= n - 7)) || (row >= n - 7 && col < 7);
    const inLogo = logo && row >= logo.start && row < logo.start + logo.side && col >= logo.start && col < logo.start + logo.side;
    if (!dark || inEye || inLogo) return;
    // Dots are not full circles: smaller or rounder ones leave gaps that some scanners can't read.
    if (design.modulePattern === 'dots') result.push({ x: col + QUIET + 0.01, y: row + QUIET + 0.01, size: 0.98, radius: 0.41, color });
    else result.push({ x: col + QUIET, y: row + QUIET, size: 1, radius: design.modulePattern === 'rounded' ? 0.3 : 0, color });
  }));
  const eye = design.eyeColor || color;
  const round = { circle: 0.5, rounded: 0.28, square: 0 }[design.eyePattern];
  for (const [x, y] of [[0, 0], [n - 7, 0], [0, n - 7]]) {
    result.push({ x: x + QUIET, y: y + QUIET, size: 7, radius: 7 * round, color: eye });
    result.push({ x: x + QUIET + 1, y: y + QUIET + 1, size: 5, radius: 5 * round, color: design.backgroundColor });
    result.push({ x: x + QUIET + 2, y: y + QUIET + 2, size: 3, radius: 3 * round, color: eye });
  }
  return result;
}

const f = (value: number) => String(Number(value.toFixed(3)));

function path({ x, y, size, radius: r }: Shape): string {
  if (r <= 0) return `M${f(x)} ${f(y)}h${f(size)}v${f(size)}h-${f(size)}z`;
  const line = Math.max(size - 2 * r, 0);
  const arc = (dx: number, dy: number) => `a${f(r)} ${f(r)} 0 0 1 ${f(dx)} ${f(dy)}`;
  return `M${f(x + r)} ${f(y)}h${f(line)}${arc(r, r)}v${f(line)}${arc(-r, r)}h-${f(line)}${arc(-r, -r)}v-${f(line)}${arc(r, -r)}z`;
}

const escapeXml = (text: string) => text.replace(/[&<>"']/g, (c) => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&apos;' })[c]!);

export function renderSvg(matrix: Matrix, design: QrDesign): string {
  const n = matrix.length;
  const size = n + 2 * QUIET;
  const frameText = design.frameText?.trim();
  const height = size + (frameText ? 6 : 0);
  let svg = `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 ${size} ${height}" width="${size * 10}" height="${height * 10}" shape-rendering="geometricPrecision"><rect width="${size}" height="${height}" fill="${design.backgroundColor}"/>`;
  let open = '';
  for (const shape of shapes(matrix, design)) {
    if (shape.color !== open) {
      svg += `${open && '"/>'}<path fill="${shape.color}" d="`;
      open = shape.color;
    }
    svg += path(shape);
  }
  svg += '"/>';
  if (design.logo) {
    const { start, side } = logoArea(n);
    const at = start + QUIET + 0.5;
    svg += `<image x="${at}" y="${at}" width="${side - 1}" height="${side - 1}" preserveAspectRatio="xMidYMid meet" href="${escapeXml(design.logo)}"/>`;
  }
  if (frameText) {
    const fontSize = Math.min(3, (size - 6) / (frameText.length * 0.62));
    svg += `<rect x="2" y="${size - 1}" width="${size - 4}" height="5" rx="1.2" fill="${design.foregroundColor}"/><text x="${size / 2}" y="${f(size + 2.55)}" text-anchor="middle" font-family="Arial, Helvetica, sans-serif" font-weight="700" font-size="${f(fontSize)}" fill="${design.backgroundColor}">${escapeXml(frameText)}</text>`;
  }
  return `${svg}</svg>`;
}

/** Whole pixels per module keep the edges sharp. */
export async function svgToPng(svg: string, minWidth: number): Promise<Blob> {
  const [, width, height] = /viewBox="0 0 (\d+) (\d+)"/.exec(svg)!.map(Number);
  const scale = Math.ceil(minWidth / width);
  const image = new Image();
  image.src = URL.createObjectURL(new Blob([svg.replace(/ width="\d+" height="\d+" shape/, ` width="${width * scale}" height="${height * scale}" shape`)], { type: 'image/svg+xml' }));
  try {
    await image.decode();
    const canvas = document.createElement('canvas');
    canvas.width = width * scale;
    canvas.height = height * scale;
    canvas.getContext('2d')!.drawImage(image, 0, 0, canvas.width, canvas.height);
    return await new Promise((resolve, reject) => canvas.toBlob((blob) => (blob ? resolve(blob) : reject(new Error('The image could not be created.'))), 'image/png'));
  } finally {
    URL.revokeObjectURL(image.src);
  }
}

const channel = (hex: string, at: number) => {
  const c = parseInt(hex.slice(at, at + 2), 16) / 255;
  return c <= 0.04045 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4;
};
const luminance = (hex: string) => 0.2126 * channel(hex, 1) + 0.7152 * channel(hex, 3) + 0.0722 * channel(hex, 5);

export const contrastWithWhite = (hex: string) => 1.05 / (luminance(hex) + 0.05);

/** The API's design rules, checked while choosing colours. Null when the design is fine. */
export function designProblem(design: QrDesign): string | null {
  const background = luminance(design.backgroundColor);
  for (const color of [design.foregroundColor, design.eyeColor || design.foregroundColor]) {
    if (luminance(color) >= background) return 'The code must be darker than its background, or many phones can’t read it.';
    if ((background + 0.05) / (luminance(color) + 0.05) < 4) return 'These colours are too similar to scan reliably. Use a darker code or a lighter background.';
  }
  return null;
}
