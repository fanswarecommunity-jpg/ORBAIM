import type { CrosshairSettings } from '../types/app';

interface CrosshairSvgProps {
  config: CrosshairSettings;
  hitmarkerActive?: boolean;
  sizePx?: number;
}

export function CrosshairSvg({ config, hitmarkerActive = false, sizePx = 64 }: CrosshairSvgProps) {
  if (!config.enabled) return null;
  const half = sizePx / 2;
  const strokeOutline = config.outlineEnabled ? '#000000' : 'transparent';

  return (
    <svg
      width={sizePx}
      height={sizePx}
      viewBox={`0 0 ${sizePx} ${sizePx}`}
      className="pointer-events-none overflow-visible"
      aria-hidden="true"
    >
      {config.circleEnabled && (
        <circle
          cx={half}
          cy={half}
          r={Math.max(3, config.circleSize)}
          fill="none"
          stroke={config.barColor}
          strokeWidth={1.5}
          opacity={0.85}
        />
      )}

      {config.barsEnabled && (
        <g>
          {/* Top */}
          <rect
            x={half - config.barThickness / 2}
            y={half - config.barGap - config.barLength}
            width={config.barThickness}
            height={config.barLength}
            fill={config.barColor}
            stroke={strokeOutline}
            strokeWidth={config.outlineEnabled ? 0.75 : 0}
          />
          {/* Bottom */}
          <rect
            x={half - config.barThickness / 2}
            y={half + config.barGap}
            width={config.barThickness}
            height={config.barLength}
            fill={config.barColor}
            stroke={strokeOutline}
            strokeWidth={config.outlineEnabled ? 0.75 : 0}
          />
          {/* Left */}
          <rect
            x={half - config.barGap - config.barLength}
            y={half - config.barThickness / 2}
            width={config.barLength}
            height={config.barThickness}
            fill={config.barColor}
            stroke={strokeOutline}
            strokeWidth={config.outlineEnabled ? 0.75 : 0}
          />
          {/* Right */}
          <rect
            x={half + config.barGap}
            y={half - config.barThickness / 2}
            width={config.barLength}
            height={config.barThickness}
            fill={config.barColor}
            stroke={strokeOutline}
            strokeWidth={config.outlineEnabled ? 0.75 : 0}
          />
        </g>
      )}

      {config.dotEnabled && (
        <circle
          cx={half}
          cy={half}
          r={Math.max(1, config.dotSize / 2)}
          fill={config.dotColor}
          stroke={strokeOutline}
          strokeWidth={config.outlineEnabled ? 0.75 : 0}
        />
      )}

      {config.hitmarkerEnabled && hitmarkerActive && (
        <g stroke="#F87171" strokeWidth={2} strokeLinecap="round">
          <line x1={half - 11} y1={half - 11} x2={half - 5} y2={half - 5} />
          <line x1={half + 11} y1={half - 11} x2={half + 5} y2={half - 5} />
          <line x1={half - 11} y1={half + 11} x2={half - 5} y2={half + 5} />
          <line x1={half + 11} y1={half + 11} x2={half + 5} y2={half + 5} />
        </g>
      )}
    </svg>
  );
}
