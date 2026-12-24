import { designProblem, encodeMatrix, renderSvg } from './qrRenderer';
import { DEFAULT_DESIGN } from './types';

const LOGO = 'data:image/png;base64,iVBORw0KGgo=';

describe('qrRenderer', () => {
  it('keeps a quiet zone of four modules on every side', () => {
    const matrix = encodeMatrix('https://example.com', false);
    const svg = renderSvg(matrix, DEFAULT_DESIGN);
    expect(svg).toContain(`viewBox="0 0 ${matrix.length + 8} ${matrix.length + 8}"`);
    expect(svg).not.toMatch(/M[0-3](\.\d+)? /);
  });

  it('uses stronger correction and clears the middle for a logo', () => {
    const plain = encodeMatrix('https://example.com/a-longer-address', false);
    const strong = encodeMatrix('https://example.com/a-longer-address', true);
    expect(strong.length).toBeGreaterThan(plain.length);
    expect(renderSvg(strong, { ...DEFAULT_DESIGN, logo: LOGO })).toContain(`href="${LOGO}"`);
  });

  it('escapes the frame text', () => {
    expect(renderSvg(encodeMatrix('x', false), { ...DEFAULT_DESIGN, frameText: '<script>&' })).toContain('&lt;script&gt;&amp;');
  });

  it('warns about colours that can’t be scanned', () => {
    expect(designProblem(DEFAULT_DESIGN)).toBeNull();
    expect(designProblem({ ...DEFAULT_DESIGN, foregroundColor: '#FFFFFF', backgroundColor: '#000000' })).toMatch(/darker/);
    expect(designProblem({ ...DEFAULT_DESIGN, eyeColor: '#BBBBBB' })).toMatch(/similar/);
  });
});
