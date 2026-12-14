import { DECIMAL_SEPARATOR, NUMBER_LOCALE } from "../lib/format";
import { useId } from "react";
import { formatAssetPrice, toFullPrice } from "../lib/priceFormat";
import type { PriceFormat } from "../lib/priceFormat";
import { AnchoredTooltip } from "./AnchoredTooltip";
import { useAnchoredTooltip } from "../hooks/useAnchoredTooltip";

type PriceValueProps = {
  value: number | null | undefined;
  format: PriceFormat;
  showPlus?: boolean;
  className?: string;
};

/** Rounded price; the full decimal form shows on hover. */
export function PriceValue({ value, format, showPlus = false, className }: PriceValueProps) {
  const tooltipId = useId();
  const tooltip = useAnchoredTooltip<HTMLSpanElement>();

  if (value == null || !Number.isFinite(value)) return <span className={className}>—</span>;

  return (
    <>
      <span
        ref={tooltip.ref}
        className={className}
        aria-describedby={tooltip.position ? tooltipId : undefined}
        onMouseEnter={tooltip.show}
        onMouseLeave={tooltip.hide}
      >
        {formatAssetPrice(value, format, NUMBER_LOCALE, showPlus)}
      </span>
      <AnchoredTooltip id={tooltipId} position={tooltip.position}>
        {toFullPrice(value).replace(".", DECIMAL_SEPARATOR)}
      </AnchoredTooltip>
    </>
  );
}
