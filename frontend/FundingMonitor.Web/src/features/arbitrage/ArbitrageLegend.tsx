/** «?» of the funding table: what its columns and signs mean. */
export function ArbitrageLegend() {
  return (
    <div className="group relative">
      <button
        type="button"
        aria-label="Пояснения к таблице арбитража"
        aria-describedby="arbitrage-table-help"
        className="icon-button font-semibold"
      >
        ?
      </button>
      <div
        id="arbitrage-table-help"
        role="tooltip"
        className="pointer-events-none absolute top-full right-0 z-[60] w-[46rem] max-w-[calc(100vw-4rem)] pt-1 opacity-0 transition-opacity group-hover:pointer-events-auto group-hover:opacity-100 group-focus-within:pointer-events-auto group-focus-within:opacity-100"
      >
        <div className="grid max-h-[75vh] gap-x-5 overflow-y-auto rounded-xl border border-[var(--tg-border)] bg-[var(--tg-bg-secondary)] p-3 panel-text leading-snug text-[var(--tg-text)] shadow-lg md:grid-cols-2">
          <div className="space-y-1">
          <p className="font-semibold">Колонки</p>
          <p><strong className="text-[var(--tg-negative)]">Short</strong> / <strong className="text-[var(--tg-positive)]">Long</strong> — на какой бирже открывать шорт и лонг. Short — биржа с более высоким APR.</p>
          <p><strong>Цена в стакане</strong> — цена входа: bid для Short (продаём), ask для Long (покупаем). Под ней объём торгов за 24 ч и открытый интерес (OI) на бирже; <span className="text-[var(--tg-warning)]">оранжевый объём</span> — меньше $1M, войти крупно сложно; <span className="text-[var(--tg-negative)]">красный</span> — меньше $100K, даже небольшая позиция сдвинет цену.</p>
          <p><strong>Спред цены</strong> — bid Short − ask Long в процентах и долларах. Плюс — вход по выгодной цене. Если биржа торгует монету пачкой («×1000» у бейджа, например 1000PEPE), её цена в стакане — за 1000 монет, а спред считается за одну. Тикер у бейджа (например, PUMPFUN) — монета называется на этой бирже иначе.</p>
          <p><strong>Ставка финансирования</strong> — ставка за одну выплату: <span className="text-[var(--tg-positive)]">зелёная</span> — нога получает, <span className="text-[var(--tg-negative)]">красная</span> — платит. Под ней интервал и число выплат в день.</p>
          <p><strong>Время выплат</strong> — ближайшая выплата в часовом поясе браузера и сколько до неё осталось.</p>
          <p><strong>Доход в сутки</strong> — фандинг пары за сутки при текущих ставках (APR / 365).</p>
          <p><strong>APR</strong> — годовая доходность пары по текущим ставкам: APR Short − APR Long с учётом частоты выплат.</p>
          <p><strong>APR 3д</strong> — тот же спред по фактическим выплатам за 3 дня, под ним за 1 и 7 дней и доля недели в плюсе. * — истории меньше окна, значение неполное.</p>
          </div>
          <div className="space-y-1 max-md:pt-2">
          <p className="font-semibold">Знаки под символом</p>
          <p><span className="text-[var(--tg-positive)]">=</span> / <span className="text-[var(--tg-negative)]">≠</span> — одинаковые / разные интервалы выплат</p>
          <p><span className="text-[var(--tg-positive)]">▲</span> / <span className="text-[var(--tg-negative)]">▼</span> — спред цены в плюс / в минус</p>
          <p><span className="text-[var(--tg-negative)]">◷2д</span> — сколько дней фандинга съедает минус по цене</p>
          <p><span className="text-[var(--tg-positive)]">5д</span> — дней подряд спред по выплатам в плюсе (<span className="text-[var(--tg-warning)]">1–3</span>, <span className="text-[var(--tg-negative)]">18ч</span> — меньше суток, <span className="text-[var(--tg-negative)]">0д</span> — по последним выплатам не в плюсе)</p>
          <p><span className="text-[var(--tg-negative)]">DEL</span> — биржа объявила делистинг контракта: новую позицию не открыть (и на вкладке фьючерсов)</p>
          <p><span className="text-[var(--tg-negative)]">ϟ</span> — всплеск: APR сейчас намного выше, чем за 3 дня</p>
          <p><span className="text-[var(--tg-positive)]">MAX</span> / <span className="text-[var(--tg-negative)]">MAX</span> — ставка у лимита биржи: получающая / платящая нога; <span className="text-[var(--tg-warning)]">MAX</span> — обе ставки у лимитов, спред зажат. Лимит виден в подсказке ставки</p>
          <p><span className="text-[var(--tg-positive)]">⇄</span> — обе ноги получают фандинг</p>
          <p><span className="text-[var(--tg-negative)]">NEW</span> — истории меньше 3 дней</p>
          <p><span className="text-[var(--accent)]">★</span> — избранная монета: звёздочка слева от символа (появляется при наведении на строку), фильтр «★ Избранное» оставляет только избранные монеты</p>
          <p>Перечёркнутый глаз справа от символа — скрыть монету со всех бирж и обеих вкладок; вернуть — в меню «Скрыто N» в строке фильтров</p>
          <p><strong>+2 пары</strong> — у монеты есть другие связки бирж, нажмите, чтобы раскрыть. Пары одной монеты объединяет серая полоса слева.</p>
          <p className="pt-1 font-semibold">Прочее</p>
          <p><span className="text-[var(--tg-warning)]">⚠ 1 мин</span> у биржи — её данные давно не обновлялись, цене и спреду нельзя доверять.</p>
          <p>Клик по строке открывает анализ пары: графики и историю выплат. Синяя полоса слева — последняя открытая пара.</p>
          <p>Пока курсор над таблицей, автообновление на паузе, чтобы строки не перескакивали.</p>
          <p>Пары с APR 0% (одинаковые ставки) не показываются: они ничего не зарабатывают.</p>
          </div>
        </div>
      </div>
    </div>
  );
}
