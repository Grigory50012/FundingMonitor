import { getExchangeTone } from "./model";

type Props = {
  exchange: string;
  url?: string | null;
  /** Extra classes, e.g. a fixed width so badges line up in a table column. */
  className?: string;
};

/** Exchange name in its colour; with a URL the whole badge opens the pair on the exchange. */
export function ExchangeLink({ exchange, url, className = "" }: Props) {
  const tone = getExchangeTone(exchange);
  const classes = `inline-flex h-6 shrink-0 items-center justify-center gap-1 rounded-md px-2 panel-text font-semibold whitespace-nowrap ${className}`;
  if (!url) return <span className={classes} style={tone}>{exchange}</span>;
  return (
    <a
      href={url}
      target="_blank"
      rel="noopener noreferrer"
      onClick={(event) => event.stopPropagation()}
      className={`${classes} transition-[filter] hover:brightness-125 focus-visible:outline-2 focus-visible:outline-[var(--tg-button)]`}
      style={tone}
      title={`Открыть ${exchange}`}
    >
      {exchange}
      <svg aria-hidden="true" className="size-2.5 opacity-70" fill="none" stroke="currentColor" viewBox="0 0 24 24">
        <path strokeLinecap="round" strokeLinejoin="round" strokeWidth={2.5} d="M7 17L17 7M9 7h8v8" />
      </svg>
    </a>
  );
}
