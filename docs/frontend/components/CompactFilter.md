# CompactFilter

Активный фильтр dashboard для выбора символа и бирж.

## Реальная реализация

```text
frontend/FundingMonitor.Web/src/features/filters/CompactFilter.tsx
```

## Props

```ts
export interface CompactFilterProps {
  selectedExchanges: ExchangeType[];
  onExchangesChange: (exchanges: ExchangeType[]) => void;
  selectedSymbol: string;
  onSymbolChange: (symbol: string) => void;
  availableSymbols: string[];
}
```

## Поведение

- Поиск монеты по `availableSymbols`: подсказки (точное совпадение, затем по началу, затем короче), стрелки ↑/↓ и `Enter` выбирают, ✕ очищает.
- Выбор бирж в выпадающем списке с галочками; пункт «Все биржи» появляется, когда что-то выбрано. Ничего не выбрано или выбраны все — фильтра нет.
- Dropdown закрывается по `Escape` или клику снаружи.
- Стиль общий с остальными фильтрами (`.dashboard-control`, `.popover`, `.popover-item`): заданный фильтр подсвечивается акцентом (`data-active`).

## Заменил legacy

`CompactFilter` заменяет удалённые `CoinSelector` и `ExchangeSelector`.

## Связанные заметки

- [[index|Frontend Components]]
- [[../../architecture/index|Архитектура]]
