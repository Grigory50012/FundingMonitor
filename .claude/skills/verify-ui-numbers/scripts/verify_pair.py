#!/usr/bin/env python3
"""Recompute the history-based numbers of one arbitrage pair from PostgreSQL
and compare them with the API; print what the dashboard must show.

Usage:
  verify_pair.py SYMBOL SHORT LONG [--api URL] [--container NAME] [--json]
  verify_pair.py --top N            # pick the N best pairs by aprSpread

Stdlib only. Ports of:
  backend  src/Modules/Arbitrage/FundingHistory/HistoricalSpreadCalculator.cs
  frontend src/features/historical-rates/aprStats.ts (calculateAprStats)
           src/widgets/pair-analysis/pairAnalysisModel.ts (periodAverage)
           src/features/arbitrage/arbitrageTableModel.ts (pairSignals: streak, spike, NEW)
Exit code: 0 all match, 1 mismatch found, 2 cannot run (API/DB unavailable, pair not found).
"""
from __future__ import annotations

import argparse
import json
import ssl
import subprocess
import sys
import time
import urllib.parse
import urllib.request
from datetime import datetime, timedelta, timezone
from decimal import Decimal, ROUND_HALF_EVEN, ROUND_HALF_UP

DAY = timedelta(days=1)
MAX_DAYS = 7
MAX_INTERVAL_HOURS = Decimal("8.5")
PERIODS = [("1 день", 1), ("2 дня", 2), ("3 дня", 3), ("7 дней", 7), ("14 дней", 14), ("21 день", 21), ("30 дней", 30)]
DEFAULT_GAP = timedelta(hours=8)

# Tolerances: the API computed its snapshot slightly before we read "now",
# so time-based values (streak, history days, share) may drift a little.
TOL = {
    "spreadApr1d": Decimal("0.01"),
    "spreadApr3d": Decimal("0.01"),
    "spreadApr7d": Decimal("0.01"),
    "positiveShare7d": Decimal("0.3"),
    "historyDays": Decimal("0.02"),
    "positiveStreakDays": Decimal("0.02"),
}


# ---------- IO ----------

def fetch_json(base: str, path: str, params: dict) -> object:
    query = urllib.parse.urlencode({k: v for k, v in params.items() if v is not None})
    url = f"{base}{path}" + (f"?{query}" if query else "")
    ctx = ssl.create_default_context()
    ctx.check_hostname = False
    ctx.verify_mode = ssl.CERT_NONE  # local dev certificate
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}), urllib.request.HTTPSHandler(context=ctx))
    with opener.open(url, timeout=20) as response:
        return json.loads(response.read().decode())


def db_payments(container: str, exchange: str, symbol: str, days: int) -> list[tuple[datetime, Decimal, bool]]:
    sql = (
        'SELECT to_char("FundingTime" AT TIME ZONE \'UTC\', \'YYYY-MM-DD"T"HH24:MI:SS.US\'), "FundingRate", "IsSpecial" '
        'FROM historical_rates."HistoricalFundingRates" '
        f"WHERE \"Exchange\" = '{exchange.replace(chr(39), '')}' AND \"NormalizedSymbol\" = '{symbol.replace(chr(39), '')}' "
        f"AND \"FundingTime\" > now() - interval '{int(days)} days' ORDER BY \"FundingTime\""
    )
    out = subprocess.run(
        ["docker", "exec", container, "psql", "-U", "postgres", "-d", "funding_monitor", "-At", "-F", "|", "-c", sql],
        capture_output=True, text=True, check=True,
    ).stdout
    rows = []
    for line in out.splitlines():
        ts, rate, special = line.split("|")
        rows.append((datetime.fromisoformat(ts).replace(tzinfo=timezone.utc), Decimal(rate), special == "t"))
    return rows


def parse_time(value: str) -> datetime:
    value = value.replace("Z", "+00:00")
    parsed = datetime.fromisoformat(value)
    return parsed if parsed.tzinfo else parsed.replace(tzinfo=timezone.utc)


# ---------- backend port: HistoricalSpreadCalculator ----------

def hours(span: timedelta) -> Decimal:
    return (Decimal(span.total_seconds()) / Decimal(3600)).quantize(Decimal("0.01"), ROUND_HALF_EVEN)


def intervals(payments, fallback):
    result = []
    for i in range(len(payments)):
        if i > 0:
            gap = hours(payments[i][0] - payments[i - 1][0])
        elif len(payments) > 1:
            gap = hours(payments[1][0] - payments[0][0])
        else:
            gap = None
        valid = gap if gap is not None and Decimal(0) < gap <= MAX_INTERVAL_HOURS else None
        prev = result[i - 1] if i > 0 else None
        fb = Decimal(fallback) if fallback and fallback > 0 else None
        result.append(valid if valid is not None else prev if prev is not None else fb)
    return result


def window_apr(short, long, now, days):
    start = now - days * DAY
    s = [r for t, r in short if start < t <= now]
    l = [r for t, r in long if start < t <= now]
    if not s or not l:
        return None
    return (sum(s) - sum(l)) * 100 * 365 / days


def annualize(rate, interval):
    return rate * 100 * 24 / interval * 365 if interval is not None and interval > 0 else None


def to_second(t):
    return t.replace(microsecond=0)


def segments(short, s_int, long, l_int, start, now):
    # Payment times are compared to the second, as in HistoricalSpreadCalculator.Segments.
    times = sorted({to_second(t) for t, _ in short + long if start < to_second(t) <= now} | {start})
    result = []
    si = li = -1
    for i, t in enumerate(times):
        end = times[i + 1] if i + 1 < len(times) else now
        while si + 1 < len(short) and to_second(short[si + 1][0]) <= t:
            si += 1
        while li + 1 < len(long) and to_second(long[li + 1][0]) <= t:
            li += 1
        if end <= t:
            continue
        spread = None
        if si >= 0 and li >= 0:
            a, b = annualize(short[si][1], s_int[si]), annualize(long[li][1], l_int[li])
            if a is not None and b is not None:
                spread = a - b
        result.append((t, end, spread))
    return result


def backend_stats(short, long, now, short_interval, long_interval):
    # FundingHistoryCache keeps 8 days of payments.
    short = [p for p in short if p[0] > now - 8 * DAY]
    long = [p for p in long if p[0] > now - 8 * DAY]
    if not short or not long:
        return None
    s_int, l_int = intervals(short, short_interval), intervals(long, long_interval)

    def coverage(payments, ints):
        start = payments[0][0] - timedelta(hours=float(ints[0] or 0))
        return Decimal((now - start).total_seconds()) / Decimal(86400)

    history_days = min(coverage(short, s_int), coverage(long, l_int))
    segs = segments(short, s_int, long, l_int, now - MAX_DAYS * DAY, now)

    known = [(e - s, sp) for s, e, sp in segs if sp is not None]
    total = sum((d for d, _ in known), timedelta())
    positive = sum((d for d, sp in known if sp > 0), timedelta())
    share = (Decimal(100) * Decimal(positive.total_seconds()) / Decimal(total.total_seconds())).quantize(Decimal("0.1"), ROUND_HALF_EVEN) if total else None

    streak = None
    if segs and segs[-1][2] is not None:
        start = segs[0][0]
        for s, e, sp in segs:
            if not (sp is not None and sp > 0):
                start = e
        streak = min(Decimal(MAX_DAYS), (Decimal((now - start).total_seconds()) / Decimal(86400)).quantize(Decimal("0.01"), ROUND_HALF_EVEN))

    return {
        "spreadApr1d": window_apr(short, long, now, 1),
        "spreadApr3d": window_apr(short, long, now, 3),
        "spreadApr7d": window_apr(short, long, now, MAX_DAYS),
        "positiveShare7d": share,
        "historyDays": min(Decimal(MAX_DAYS), history_days.quantize(Decimal("0.01"), ROUND_HALF_EVEN)),
        "positiveStreakDays": streak,
    }


# ---------- frontend port: calculateAprStats + periodAverage + signals ----------

def apr_stats(payments, now):
    """calculateAprStats for one exchange; now is floored to the minute like usePairHistory."""
    payments = [p for p in payments if p[0] <= now]
    if not payments:
        return {}
    oldest = payments[0][0]
    first_gap = payments[1][0] - oldest if len(payments) > 1 else DEFAULT_GAP
    result = {}
    for label, days in PERIODS:
        start = now - days * DAY
        window = [r for t, r in payments if t > start]
        if not window:
            continue
        partial = oldest - start > first_gap
        total_pct = sum(window) * 100
        result[label] = {
            "apr": total_pct * 365 / days,
            "totalPct": total_pct,
            "count": len(window),
            "avgPct": total_pct / len(window),
            "partial": partial,
            "coveredDays": Decimal((now - oldest).total_seconds()) / Decimal(86400) if partial else Decimal(days),
        }
    return result


def streak_text(streak):
    if streak is None:
        return None
    if streak >= 7:
        return "7д+"
    if streak >= 1:
        return f"{int(streak)}д"
    if streak > 0:
        h = int(streak * 24)
        return f"{h}ч" if h else "<1ч"
    return "0д"


def fmt(value, digits=4):
    if value is None:
        return "—"
    if isinstance(value, bool):
        return "да" if value else "нет"
    q = Decimal(value).quantize(Decimal(1).scaleb(-digits), ROUND_HALF_UP)
    return f"{q:+}" if digits else str(q)


def run_frontend(row, history, now):
    """Runs frontend_calc.mjs (the real *Model.ts files) on API data; None when node is unavailable."""
    import shutil
    import tempfile
    from pathlib import Path
    if shutil.which("node") is None:
        return None
    here = Path(__file__).resolve()
    repo = here.parents[4]
    with tempfile.NamedTemporaryFile("w", suffix=".json", delete=False) as handle:
        json.dump({"row": row, "history": history, "nowMs": int(now.timestamp() * 1000)}, handle)
        path = handle.name
    try:
        out = subprocess.run(["node", str(here.parent / "frontend_calc.mjs"), str(repo), path],
                             capture_output=True, text=True, check=True).stdout
        return json.loads(out)
    finally:
        Path(path).unlink(missing_ok=True)


# ---------- main ----------

def find_row(rows, symbol, short, long):
    for row in rows:
        if row["symbol"].upper() == symbol.upper() and row["shortExchange"].lower() == short.lower() and row["longExchange"].lower() == long.lower():
            return row
    return None


def legs(row):
    a = {"exchange": row["exchangeA"], "symbol": row["symbolA"], "interval": row.get("fundingIntervalHoursA")}
    b = {"exchange": row["exchangeB"], "symbol": row["symbolB"], "interval": row.get("fundingIntervalHoursB")}
    return (a, b) if row["shortExchange"] == row["exchangeA"] else (b, a)


def verify(args, row, fetched_at):
    short_leg, long_leg = legs(row)
    report = {"pair": f"{row['symbol']} Short {short_leg['exchange']} ({short_leg['symbol']}) / Long {long_leg['exchange']} ({long_leg['symbol']})",
              "checks": [], "mismatches": 0, "specialRates": []}

    def check(layer, name, expected, actual, tol=Decimal(0)):
        if expected is None or actual is None:
            ok = expected is None and actual is None
        elif isinstance(expected, (bool, str)):
            ok = expected == actual
        else:
            ok = abs(Decimal(str(expected)) - Decimal(str(actual))) <= tol
        report["checks"].append({"layer": layer, "name": name, "db": expected, "other": actual, "ok": ok})
        if not ok:
            report["mismatches"] += 1

    # Layer 1: DB vs /api/v1/History (the endpoint the chart and APR table use).
    payments = {}
    api_history = {}
    for leg in (short_leg, long_leg):
        db_rows = db_payments(args.container, leg["exchange"], leg["symbol"], 31)
        # One-off rates for corporate events are not funding: FundingHistoryCache and usePairHistory drop them.
        payments[leg["exchange"]] = [(t, r) for t, r, special in db_rows if not special]
        report["specialRates"] += [f"{leg['exchange']} {t:%Y-%m-%d %H:%M} UTC {fmt(r * 100, 3)}%" for t, r, special in db_rows if special]
        frm = (fetched_at - 31 * DAY).strftime("%Y-%m-%dT%H:%M:%S")
        api_rows = fetch_json(args.api, "/api/v1/History", {"symbol": leg["symbol"], "exchanges": leg["exchange"], "from": frm})
        api_history[leg["exchange"]] = api_rows
        api_set = {(parse_time(r["fundingTime"]).replace(microsecond=0), Decimal(str(r["fundingRate"])), bool(r["isSpecial"])) for r in api_rows}
        db_set = {(t.replace(microsecond=0), r.normalize(), s) for t, r, s in db_rows if t > fetched_at - 31 * DAY}
        api_set = {(t, r.normalize(), s) for t, r, s in api_set}
        check("БД→API History", f"{leg['exchange']} {leg['symbol']}: выплат за 31 д", len(db_set), len(api_set))
        diff = db_set ^ api_set
        if diff:
            sample = sorted(diff)[:3]
            report["checks"].append({"layer": "БД→API History", "name": f"{leg['exchange']}: расходятся выплаты (пример)",
                                     "db": str([(t.isoformat(), str(r), "разовая" if s else "обычная") for t, r, s in sample]), "other": f"{len(diff)} шт.", "ok": False})
            report["mismatches"] += 1

    short_p, long_p = payments[short_leg["exchange"]], payments[long_leg["exchange"]]

    # Layer 2: DB recomputation vs /api/v1/Arbitrage/funding history fields.
    stats = backend_stats(short_p, long_p, fetched_at, short_leg["interval"], long_leg["interval"]) or {}
    for name, tol in TOL.items():
        actual = row.get(name)
        check("БД→API funding", name, stats.get(name), None if actual is None else Decimal(str(actual)), tol)

    # Layer 3: what the screen must show.
    ui_now = fetched_at.replace(second=0, microsecond=0)
    per_exchange = {ex: apr_stats(p, ui_now) for ex, p in ((short_leg["exchange"], short_p), (long_leg["exchange"], long_p))}
    s_stats, l_stats = per_exchange[short_leg["exchange"]], per_exchange[long_leg["exchange"]]
    ui = {"aprTable": [], "signals": {}, "header": {}}
    for label, _ in PERIODS:
        s, l = s_stats.get(label), l_stats.get(label)
        ui["aprTable"].append({
            "period": label,
            "short": s and {"apr": fmt(s["apr"], 2), "partial": s["partial"], "sumPct": fmt(s["totalPct"], 3), "count": s["count"], "avgPct": fmt(s["avgPct"], 3), "coveredDays": fmt(s["coveredDays"], 1)},
            "long": l and {"apr": fmt(l["apr"], 2), "partial": l["partial"], "sumPct": fmt(l["totalPct"], 3), "count": l["count"], "avgPct": fmt(l["avgPct"], 3), "coveredDays": fmt(l["coveredDays"], 1)},
            "spread": fmt(s["apr"] - l["apr"], 2) if s and l else None,
            # Header of the chart: "ср. за …" (view Спред) and "итого за …" (view Накоплено).
            "avgSpreadHeader": fmt(s["apr"] - l["apr"], 2) if s and l else None,
            "totalHeader": fmt(s["totalPct"] - l["totalPct"], 3) if s and l else None,
            "partialStar": bool(s and l and (s["partial"] or l["partial"])),
        })

    streak = row.get("positiveStreakDays")
    apr, past = row.get("aprSpread"), row.get("spreadApr3d")
    ui["signals"] = {
        "streak": streak_text(None if streak is None else Decimal(str(streak))),
        "spike ϟ": apr is not None and past is not None and apr > 3 * past and apr - past > 100,
        "NEW": row.get("historyDays") is not None and row["historyDays"] < 3,
        "APR 3д (колонка)": fmt(past, 2) if past is not None else None,
    }
    # Signals the table derives from API fields; recompute from the DB values too.
    db_streak = stats.get("positiveStreakDays")
    check("БД→знаки", "знак дней в плюсе", streak_text(db_streak), ui["signals"]["streak"])
    db_new = stats.get("historyDays") is not None and stats["historyDays"] < 3
    check("БД→знаки", "знак NEW", db_new, ui["signals"]["NEW"])
    # Layer 3b: the real frontend code (aprStats.ts, pairSignals) on the API data vs the DB recomputation.
    front = run_frontend(row, api_history, ui_now)
    if front is None:
        report["checks"].append({"layer": "БД→код фронтенда", "name": "node недоступен, слой пропущен", "db": None, "other": None, "ok": True})
    else:
        by_key = {(st["exchange"], st["period"]): st for st in front["aprStats"]}
        for exchange, stats_by_period in per_exchange.items():
            for label, _ in PERIODS:
                mine, theirs = stats_by_period.get(label), by_key.get((exchange, label))
                check("БД→код фронтенда", f"APR {exchange} {label}", mine and mine["apr"],
                      theirs and Decimal(str(theirs["apr"])), Decimal("0.0001"))
                if mine and theirs:
                    check("БД→код фронтенда", f"звёздочка {exchange} {label}", mine["partial"], theirs["partial"])
        signals = {sig["key"]: sig["text"] for sig in front["signals"]}
        ui["signals"]["фронтенд показывает"] = " ".join(sig["text"] for sig in front["signals"])
        check("БД→код фронтенда", "знак дней в плюсе", streak_text(db_streak), signals.get("streak"))
        check("БД→код фронтенда", "знак NEW", db_new, "new" in signals)
        db_spike = apr is not None and stats.get("spreadApr3d") is not None and Decimal(str(apr)) > 3 * stats["spreadApr3d"] and Decimal(str(apr)) - stats["spreadApr3d"] > 100
        check("БД→код фронтенда", "знак ϟ", db_spike, "spike" in signals)
    ui["live"] = {"aprSpread": fmt(apr, 2), "note": "живой APR в базе не хранится — сверять только API ↔ экран"}
    report["ui"] = ui
    report["fetchedAtUtc"] = fetched_at.isoformat()
    return report


def print_report(report, verbose=False):
    print(f"\n=== {report['pair']}  (API прочитан {report['fetchedAtUtc']}) ===")
    def show(value):
        if isinstance(value, Decimal):
            q = value.quantize(Decimal("0.0001"), ROUND_HALF_UP).normalize()
            return "0" if q.is_zero() else f"{q:f}"
        return {True: "да", False: "нет", None: "—"}.get(value, value) if isinstance(value, (bool, type(None))) else value

    layers = {}
    for c in report["checks"]:
        ok, total = layers.get(c["layer"], (0, 0))
        layers[c["layer"]] = (ok + c["ok"], total + 1)
    for layer, (ok, total) in layers.items():
        print(f"  {'OK' if ok == total else 'XX'} {layer}: сошлось {ok} из {total}")
    for c in report["checks"]:
        if verbose or not c["ok"]:
            mark = "OK " if c["ok"] else "XX "
            print(f"    {mark}[{c['layer']}] {c['name']}: БД={show(c['db'])}  другой слой={show(c['other'])}")
    if report["specialRates"]:
        print(f"\n  Разовые ставки, исключены из расчётов: {'; '.join(report['specialRates'])}")
    print("\n  Ожидается на экране (таблица APR под графиком; * — неполная история):")
    print(f"  {'период':9} {'Short':>12} {'Long':>12} {'Спред APR':>12} {'итого %':>10}")
    for r in report["ui"]["aprTable"]:
        s = r["short"]["apr"] + ("*" if r["short"]["partial"] else "") if r["short"] else "—"
        l = r["long"]["apr"] + ("*" if r["long"]["partial"] else "") if r["long"] else "—"
        print(f"  {r['period']:9} {s:>12} {l:>12} {r['spread'] or '—':>12} {r['totalHeader'] or '—':>10}")
    print(f"\n  Знаки в таблице арбитража: {report['ui']['signals']}")
    print(f"  Живой APR (только API↔экран): {report['ui']['live']['aprSpread']}")
    print(f"\n  Итог: {'расхождений нет' if report['mismatches'] == 0 else str(report['mismatches']) + ' расхождений'}")


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("symbol", nargs="?", help="coin as in the table, e.g. PEPE-USDT")
    parser.add_argument("short", nargs="?", help="Short exchange: Binance | Bybit | OKX")
    parser.add_argument("long", nargs="?", help="Long exchange")
    parser.add_argument("--top", type=int, help="verify the N best pairs by aprSpread instead")
    parser.add_argument("--api", default="https://localhost:5001")
    parser.add_argument("--container", default="funding_monitor_db")
    parser.add_argument("--verbose", action="store_true", help="list every check, not only mismatches")
    parser.add_argument("--json", action="store_true", help="print the full report as JSON")
    args = parser.parse_args()

    try:
        params = {"symbol": args.symbol} if args.symbol and not args.top else {}
        rows = fetch_json(args.api, "/api/v1/Arbitrage/funding", params)
        fetched_at = datetime.now(timezone.utc)
    except Exception as error:  # noqa: BLE001
        print(f"API недоступен ({args.api}): {error}", file=sys.stderr)
        return 2

    if args.top:
        targets = rows[: args.top]
    else:
        if not (args.symbol and args.short and args.long):
            parser.error("give SYMBOL SHORT LONG or --top N")
        row = find_row(rows, args.symbol, args.short, args.long)
        if row is None:
            options = [f"{r['shortExchange']}/{r['longExchange']}" for r in rows if r["symbol"].upper() == args.symbol.upper()]
            print(f"Пара не найдена в ответе API. Есть направления: {options or 'нет'}", file=sys.stderr)
            return 2
        targets = [row]

    total = 0
    reports = []
    for row in targets:
        try:
            report = verify(args, row, fetched_at)
        except subprocess.CalledProcessError as error:
            print(f"БД недоступна: {error.stderr}", file=sys.stderr)
            return 2
        total += report["mismatches"]
        reports.append(report)
        if not args.json:
            print_report(report, args.verbose)
    if args.json:
        print(json.dumps(reports, ensure_ascii=False, indent=2, default=str))
    return 1 if total else 0


if __name__ == "__main__":
    sys.exit(main())
