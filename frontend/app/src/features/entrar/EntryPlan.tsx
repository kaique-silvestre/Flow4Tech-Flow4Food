type Mesa = {
  x: number;
  y: number;
  /** Half of the width and of the height of the top. */
  w: number;
  h: number;
  numero: number;
  redonda?: boolean;
  /** People are sitting: the top is filled. */
  ocupada?: boolean;
};

const MESAS: readonly Mesa[] = [
  { x: 120, y: 128, w: 42, h: 42, numero: 1, redonda: true },
  { x: 300, y: 128, w: 42, h: 42, numero: 2, redonda: true, ocupada: true },
  { x: 480, y: 128, w: 42, h: 42, numero: 3, redonda: true },
  { x: 150, y: 310, w: 74, h: 38, numero: 4, ocupada: true },
  { x: 390, y: 310, w: 74, h: 38, numero: 5 },
  { x: 120, y: 490, w: 40, h: 40, numero: 6 },
  { x: 300, y: 490, w: 40, h: 40, numero: 7, ocupada: true },
  { x: 480, y: 490, w: 40, h: 40, numero: 8 },
];

/** Chairs of a table, as [x, y, degrees]: around a round top, along the long sides of a wide one, one per side of a square. */
function cadeiras({ x, y, w, h, redonda }: Mesa): [number, number, number][] {
  const fora = 15;
  if (redonda) {
    return [45, 135, 225, 315].map((g) => {
      const rad = (g * Math.PI) / 180;
      return [x + Math.sin(rad) * (w + fora), y - Math.cos(rad) * (w + fora), g];
    });
  }

  if (w > h) {
    return [-w / 2, w / 2].flatMap((dx): [number, number, number][] => [
      [x + dx, y - h - fora, 0],
      [x + dx, y + h + fora, 180],
    ]);
  }

  return [
    [x, y - h - fora, 0],
    [x + w + fora, y, 90],
    [x, y + h + fora, 180],
    [x - w - fora, y, 270],
  ];
}

/** The dining room seen from above: the drawing of the entry panel. Decorative, it shows no real table. */
export function EntryPlan() {
  return (
    <svg className="entry-plan" viewBox="0 0 720 620" preserveAspectRatio="xMinYMid meet" aria-hidden="true">
      {/* Walls, with the door open at the bottom, and the bar along the right side. */}
      <path className="entry-plan-wall" d="M175 600H24V20h672v580H245" />
      <path d="M175 600v-70a70 70 0 0 1 70 70" strokeDasharray="4 7" />
      <path d="M696 70h-84v400h84" />
      <path d="M634 70v400" />
      {[120, 195, 270, 345, 420].map((y) => (
        <circle key={y} cx={588} cy={y} r={12} />
      ))}
      {MESAS.map((mesa) => (
        <g key={mesa.numero} data-ocupada={mesa.ocupada}>
          {cadeiras(mesa).map(([cx, cy, graus]) => (
            <path
              key={`${cx} ${cy}`}
              d="M-14 5v-3a8 8 0 0 1 8-8h12a8 8 0 0 1 8 8v3"
              transform={`translate(${cx} ${cy}) rotate(${graus})`}
            />
          ))}
          <rect
            className="entry-plan-top"
            x={mesa.x - mesa.w}
            y={mesa.y - mesa.h}
            width={mesa.w * 2}
            height={mesa.h * 2}
            rx={mesa.redonda ? mesa.w : 8}
          />
          <text x={mesa.x} y={mesa.y} dy="0.36em">
            {mesa.numero}
          </text>
        </g>
      ))}
    </svg>
  );
}
