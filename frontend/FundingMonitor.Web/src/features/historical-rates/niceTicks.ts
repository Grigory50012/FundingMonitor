const STEP_FACTORS = [1, 2, 2.5, 5, 10];

export function niceTicks(min: number, max: number, targetCount = 5) {
  min = Math.min(min, 0);
  max = Math.max(max, 0);

  const approximateStep = (max - min) / Math.max(1, targetCount) || 0.1;
  const exponent = Math.floor(Math.log10(approximateStep));
  const scale = 10 ** exponent;
  const factorIndex = STEP_FACTORS.findIndex((value) => value * scale >= approximateStep);
  const step = STEP_FACTORS[factorIndex] * scale;
  const initial = getBounds(min, max, step);
  let bounds = initial;
  if (initial.roundingSpace > initial.roundedHeight * 0.2) {
    const smallerStep = factorIndex === 0 ? 5 * (scale / 10) : STEP_FACTORS[factorIndex - 1] * scale;
    const smaller = getBounds(min, max, smallerStep);
    if (smaller.last - smaller.first <= 9) bounds = smaller;
  }

  const { first, last, multiple } = bounds;
  const domain: [number, number] = [multiple(first), multiple(last)];
  const ticks = Array.from({ length: last - first + 1 }, (_, index) => multiple(first + index));
  return { domain, ticks };
}

function getBounds(min: number, max: number, step: number) {
  const multiple = (index: number) => Number((index * step).toPrecision(15));
  let first = Math.round(min / step);
  let last = Math.round(max / step);
  if (multiple(first) > min) first--;
  if (multiple(last) < max) last++;
  if (first === last) {
    first = -1;
    last = 1;
  }

  const roundedHeight = multiple(last - first);
  const roundingSpace = (min - multiple(first)) + (multiple(last) - max);
  const padding = roundedHeight * 0.05;
  if (min - multiple(first) < padding) first--;
  if (multiple(last) - max < padding) last++;

  return { first, last, multiple, roundedHeight, roundingSpace };
}
