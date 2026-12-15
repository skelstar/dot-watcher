// A runner on a group's watch page shown by race number (.ai/plans/scan-and-run.md, "Race numbers on the map"): a small
// dot on their position and their whole number on a tag running up and to the right at 45°, its square point aimed at
// the dot. A tag moved away into a group (see raceTags.ts) is joined to its dot by a thin line. With no number, under
// a group's No names rule, just the dot. The marker element is 0 × 0 at the position; everything is drawn around it.

import { DOT_RADIUS, TAG_HEIGHT, isGrouped, type ScreenPoint } from '../raceTags.ts'

interface Props {
  /** The number on the tag; null draws the dot alone (No names). */
  number: string | null
  colour: string
  /** From the dot to the tag's point, in px. */
  offset: ScreenPoint
  /** Faded: no position for a while. */
  stale?: boolean
  onClick?: () => void
}

/** Room around the dot for a grouped tag a few tags away, at full length. */
const HALF = 150
/** The tag's monospace digits at 12px: about this wide each. */
const CHAR_WIDTH = 7.3

export default function RaceTag({ number, colour, offset, stale, onClick }: Props) {
  const tip = { x: HALF + offset.x, y: HALF + offset.y }
  const pointLength = TAG_HEIGHT / 2
  const bodyLength = number ? number.length * CHAR_WIDTH + 10 : 0
  return (
    <div style={{ position: 'relative', width: 0, height: 0 }}>
      <svg
        width={HALF * 2}
        height={HALF * 2}
        style={{ position: 'absolute', left: -HALF, top: -HALF, overflow: 'visible', pointerEvents: 'none', opacity: stale ? 0.5 : 1 }}
        aria-label={number ? `Number ${number}` : 'A runner'}
        role="img"
      >
        {number && isGrouped(offset) && (
          <line x1={HALF} y1={HALF} x2={tip.x} y2={tip.y} stroke={colour} strokeWidth={1.2} />
        )}
        {number && (
          <g
            transform={`translate(${tip.x} ${tip.y}) rotate(-45)`}
            style={{ pointerEvents: onClick ? 'auto' : 'none', cursor: onClick ? 'pointer' : undefined }}
            onClick={onClick}
          >
            <polygon points={`0,0 ${pointLength},${-TAG_HEIGHT / 2} ${pointLength},${TAG_HEIGHT / 2}`} fill={colour} />
            <rect x={pointLength - 0.5} y={-TAG_HEIGHT / 2} width={bodyLength + 0.5} height={TAG_HEIGHT} fill={colour} />
            <text
              x={pointLength + 5}
              y={0}
              dominantBaseline="central"
              fill="#fff"
              fontFamily="ui-monospace, SFMono-Regular, Menlo, monospace"
              fontSize={12}
              fontWeight={700}
            >
              {number}
            </text>
          </g>
        )}
        <circle
          cx={HALF}
          cy={HALF}
          r={DOT_RADIUS}
          fill={colour}
          stroke="#fff"
          strokeWidth={2}
          style={{ pointerEvents: onClick ? 'auto' : 'none', cursor: onClick ? 'pointer' : undefined }}
          onClick={onClick}
        />
      </svg>
    </div>
  )
}
