import { useState } from "react";
import { coinIconUrl, coinInitial, iconState, rememberIconState, type IconState } from "./coinIconModel";

/**
 * Round coin icon of a fixed size, so it never moves the text next to it. While the icon loads the circle is
 * empty; a coin without an icon (new listings, many stocks) keeps a neutral circle with its first letter.
 */
export function CoinIcon({ coin, assetType, size = 16 }: { coin: string; assetType?: string | null; size?: number }) {
  const url = coinIconUrl(coin, assetType);
  // Keyed by address: a row that switches to another coin starts over.
  const [known, setKnown] = useState<{ url: string; state: IconState }>({ url, state: iconState(url) });
  const state = known.url === url ? known.state : iconState(url);
  const settle = (next: Exclude<IconState, "loading">) => {
    rememberIconState(url, next);
    setKnown({ url, state: next });
  };

  return (
    <span
      aria-hidden="true"
      className="relative inline-flex shrink-0 select-none items-center justify-center overflow-hidden rounded-full font-semibold leading-none"
      style={{
        width: size,
        height: size,
        fontSize: Math.round(size * 0.55),
        backgroundColor: state === "loaded" ? undefined : "var(--tg-bg-tertiary)",
        color: "var(--tg-text-secondary)",
      }}
    >
      {state === "missing" && coinInitial(coin)}
      {state !== "missing" && (
        <img
          src={url}
          alt=""
          width={size}
          height={size}
          decoding="async"
          draggable={false}
          className="absolute inset-0 size-full"
          style={{ opacity: state === "loaded" ? 1 : 0 }}
          onLoad={() => settle("loaded")}
          onError={() => settle("missing")}
        />
      )}
    </span>
  );
}
