import { Box, Typography } from '@mui/material';
import { useEffect, useRef, useState } from 'react';
import { formatDate, formatNumber, humanize } from '../../../shared/utils/format';
import type { DailyScans } from '../api';

const HEIGHT = 240;
const PAD = { top: 12, right: 8, bottom: 26, left: 44 };

/** A round axis top: 1, 2 or 5 times a power of ten, and at least 4 so the steps are whole scans. */
export function axisTop(max: number): number {
  if (max <= 4) return 4;
  const power = 10 ** Math.floor(Math.log10(max));
  return [1, 2, 4, 5, 10].map((m) => m * power).find((v) => v >= max)!;
}

/** Scans (or another count) per day as columns. Arrow keys or the pointer show one day's value; the table under the chart lists them all. */
export function ScanTrend({ data, unit = ['scan', 'scans'] }: { data: DailyScans[]; unit?: [one: string, many: string] }) {
  const box = useRef<HTMLDivElement>(null);
  const [width, setWidth] = useState(640);
  const [active, setActive] = useState<number | null>(null);
  useEffect(() => {
    if (!box.current) return;
    const observer = new ResizeObserver(([entry]) => setWidth(Math.max(entry.contentRect.width, 240)));
    observer.observe(box.current);
    return () => observer.disconnect();
  }, []);

  const top = axisTop(Math.max(...data.map((d) => d.scans), 0));
  const plotWidth = width - PAD.left - PAD.right;
  const plotHeight = HEIGHT - PAD.top - PAD.bottom;
  const step = plotWidth / data.length;
  const bar = Math.min(Math.max(step - 2, 1), 24);
  const y = (value: number) => PAD.top + plotHeight * (1 - value / top);
  const every = Math.max(Math.ceil(data.length / Math.max(Math.floor(plotWidth / 90), 1)), 1);
  const label = (date: string) => formatDate(date).slice(0, 6);
  const move = (by: number) => setActive((i) => Math.min(Math.max((i ?? (by > 0 ? -1 : data.length)) + by, 0), data.length - 1));
  const shown = active === null ? null : data[active];
  const total = data.reduce((sum, d) => sum + d.scans, 0);

  return (
    <Box ref={box} sx={{ position: 'relative', width: '100%' }}>
      <Box
        component="svg" width="100%" height={HEIGHT} viewBox={`0 0 ${width} ${HEIGHT}`} role="img" tabIndex={0}
        aria-label={`${humanize(unit[1])} per day, ${formatDate(data[0]?.date)} to ${formatDate(data.at(-1)?.date)}, ${formatNumber(total)} in total. Use the arrow keys to read each day.`}
        onPointerMove={(e) => { const r = e.currentTarget.getBoundingClientRect(); const i = Math.floor((e.clientX - r.left - PAD.left) / step); setActive(i >= 0 && i < data.length ? i : null); }}
        onPointerLeave={() => setActive(null)} onBlur={() => setActive(null)}
        onKeyDown={(e) => { if (e.key === 'ArrowRight') { move(1); e.preventDefault(); } if (e.key === 'ArrowLeft') { move(-1); e.preventDefault(); } }}
        sx={{ display: 'block', color: 'text.secondary', '&:focus-visible': { outline: '2px solid', outlineColor: 'primary.main', borderRadius: 1 } }}
      >
        {[0, 0.5, 1].map((t) => (
          <g key={t}>
            <Box component="line" x1={PAD.left} x2={width - PAD.right} y1={y(top * t)} y2={y(top * t)} sx={{ stroke: (th) => th.palette.divider }} />
            <text x={PAD.left - 8} y={y(top * t) + 4} textAnchor="end" fontSize="12" fill="currentColor">{formatNumber(top * t)}</text>
          </g>
        ))}
        {data.map((d, i) => {
          const x = PAD.left + i * step + (step - bar) / 2;
          const h = (plotHeight * d.scans) / top;
          const r = Math.min(4, bar / 2, h);
          return (
            <g key={d.date}>
              {h > 0 ? (
                <Box component="path" d={`M${x} ${y(0)}v${-(h - r)}q0 ${-r} ${r} ${-r}h${bar - 2 * r}q${r} 0 ${r} ${r}v${h - r}z`}
                  sx={{ fill: (th) => th.palette.primary.main, opacity: active === null || active === i ? 1 : 0.45 }} />
              ) : null}
              {i % every === 0 && PAD.left + i * step + 36 < width ? <text x={PAD.left + i * step + step / 2} y={HEIGHT - 6} textAnchor="middle" fontSize="12" fill="currentColor">{label(d.date)}</text> : null}
            </g>
          );
        })}
      </Box>
      {shown && active !== null ? (
        <Box role="status" sx={{ position: 'absolute', top: 0, left: Math.min(Math.max(PAD.left + (active + 0.5) * step, 70), width - 70), transform: 'translateX(-50%)', px: 1.25, py: 0.75, bgcolor: 'background.paper', border: '1px solid', borderColor: 'divider', borderRadius: 1, boxShadow: 2, pointerEvents: 'none', whiteSpace: 'nowrap' }}>
          <Typography variant="body2" sx={{ fontWeight: 600 }}>{formatNumber(shown.scans)} {unit[shown.scans === 1 ? 0 : 1]}</Typography>
          <Typography variant="caption" color="textSecondary">{formatDate(shown.date)}</Typography>
        </Box>
      ) : null}
    </Box>
  );
}
