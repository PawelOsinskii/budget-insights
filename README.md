# 💰 Budget Insights

[![CI](https://github.com/PawelOsinskii/budget-insights/actions/workflows/ci.yml/badge.svg)](https://github.com/PawelOsinskii/budget-insights/actions/workflows/ci.yml)
[![E2E report](https://img.shields.io/badge/Playwright-test%20report-2EAD33?logo=playwright&logoColor=white)](https://pawelosinskii.github.io/budget-insights/)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)
![React](https://img.shields.io/badge/React-19-20232A?logo=react&logoColor=61DAFB)
![License: MIT](https://img.shields.io/badge/license-MIT-blue)

**Where does my money go – and how much will we have in two years?** A local-first home budget app for one person or a whole family:
drop in bank statements (PDF or CSV, from any bank and several accounts), and it builds monthly charts by category, never counts
a transaction or a transfer between your own accounts twice, asks smart questions about cash and recurring payments,
finds unusual months, suggests what to cut and forecasts your savings – including the month your car loan ends.

> 🇵🇱 **Budżet domowy dla osoby albo całej rodziny.** Wgrywasz wyciągi z banków (PDF lub CSV – PKO BP, Pekao, mBank, Millennium,
> Erste, Revolut i inne), a aplikacja pokazuje wydatki według kategorii, bilans miesiąca, nietypowe miesiące, kto na co wydaje,
> podpowiada, gdzie oszczędzić, i prognozuje oszczędności (z końcami rat i celem). Pyta o wypłaty gotówki i regularne przelewy,
> nieznane firmy rozpoznaje z pomocą Claude (same nazwy, bez kwot). Działa tylko na Twoim komputerze.
> **Instrukcja po polsku: [docs/instrukcja.md](docs/instrukcja.md).**

<p>
  <img src="docs/screenshots/overview.png" width="64%" alt="Monthly overview: tiles, savings tips, category bars and trend chart" />
  <img src="docs/screenshots/phone-dark.png" width="30%" alt="Phone, dark mode" />
</p>

## Why

I wanted to know where my money actually goes each month – across several bank accounts – without uploading
my statements to someone else's cloud. Bank apps show transactions; they don't tell you that you went to Żabka
23 times last month, or that restaurants are up 60% versus your average. So this app does exactly that,
**on your own computer**: your statements and the database never leave your machine and never go to the repository.

## Features

- **Import from any bank** – PDF monthly statements and CSV history exports. The app detects the format by content,
  finds the header row and the columns by name (Polish and English), understands `1 234,56`, `1.234,56 PLN`, `-1234.56`,
  separate debit/credit columns and Windows-1250 files. Unknown CSV layout? Point at the columns once.
- **One person or the whole family** – choose at the start; each account belongs to a person, the overview shows
  the family total or one person. Transfers between family accounts (e.g. to the shared account) are not spending.
- **Never counts twice** – re-uploading the same statement or overlapping statements adds nothing, while two identical
  purchases on the same day stay two; transfers between your own accounts (same amount, opposite sign, another account,
  within 3 days) are excluded from income and expenses.
- **History limit** – 1, 2, 3 or 5 years back (default 2); older operations are skipped with a clear message.
- **📈 Statistics (last 12 months)** – average spending, income and what's left; **months that stand out** (spending ≥ 25%
  and ≥ 500 zł above the median of the other months) with the categories that caused it; a **category × month heatmap**
  with the record month of each category; a ranking with 3-month trends; **who spends on what** in a family;
  and a **family savings plan** – tick what you agree on (cancel a subscription, −20% on bars…) and see the yearly total.
- **🔮 Savings forecast** – your saving pace is the **median** balance of the last 3 / 6 / 12 full months, so one expensive
  month doesn't distort it, and big one-off expenses (e.g. a holiday) are left out unless you tick them back in. Set the month
  of the **last instalment** of a loan or leasing and the forecast steps up from the next month; add future instalments that
  aren't in your statements yet; see the line with your savings plan and **when you reach a goal** (1–5 years ahead).
- **❓ To explain** – a queue of what the app can't categorize on its own, biggest amounts first: regular payments
  detected by rhythm (weekly / every 2 weeks / monthly – e.g. 200 zł cash every week, 150 zł BLIK to the same person),
  single ATM withdrawals (can be **split** across categories, e.g. 250 zł groceries + 150 zł tutoring) and unknown merchants.
  One answer can become a rule – optionally tied to the amount – so future statements are categorized automatically.
- **🤖 Recognize unknown merchants with Claude** – no API key and nothing sent automatically: the app builds a prompt with
  **only the merchant names** you tick (no amounts, dates or account numbers), you paste it into Claude, paste the JSON answer
  back, review a preview (confidence, editable category, low-confidence items unticked) and save the result as rules.
- **Automatic categories** – a built-in dictionary of Polish and well-known European merchants (Biedronka, Żabka, Orlen, Bolt,
  Netflix, Multisport, Lidl, Albert Heijn, Systembolaget…) plus your own rules. Change one transaction's category and the app
  offers a rule for all similar ones. Separate categories for **taxes & ZUS**, **benefits** (ZUS, 800+), **loans**, **cash
  withdrawals** and **transfers to people** (BLIK), so the big numbers are never hidden in "Other".
- **Real-world statements** – your own transfers are recognized even via Revolut / PayPal or with a family surname, while a salary
  from a company in the same bank still counts as income; money moved to **term deposits** is shown separately
  ("how much went to deposits") instead of disappearing; payment processors (PayU, Przelewy24, Autopay…) are stripped from names.
- **Monthly overview** – income, expenses, balance and savings rate; spending by category; day-by-day spending;
  running balance; income vs. expenses across months (each chart has hover details and a data table).
- **💡 Where to save** – computed from your data, with a yearly figure for each tip:
  - categories that grew against your 3-month average (essentials like groceries and rent are left out),
  - small purchases repeated often (e.g. 9 coffees / snacks at the same place),
  - recurring payments detected automatically (3+ consecutive months, amount within ±10%) – with a yearly total.
- **"What if" simulator** – cut a category by X% and see what it means per year.
- **Try it without your data** – one click loads ~2 years of statements of a fictional family (2 people, 4 banks).

### Screenshots

All screenshots show the built-in **fictional family** (Jan and Maria) – no real data.

| Statistics: unusual months and category heatmap | Savings forecast with loan end dates |
|---|---|
| <img src="docs/screenshots/stats.png" alt="Statistics: averages, unusual month, category × month heatmap" /> | <img src="docs/screenshots/forecast.png" alt="Savings forecast: typical pace, 2-year projection, recurring payments with last instalment" /> |

| Recognize unknown merchants with Claude | Questions (phone) | Family setup (phone) | Statistics (phone, dark) |
|---|---|---|---|
| <img src="docs/screenshots/claude.png" width="420" alt="Claude flow: tick merchants, copy prompt, paste answer" /> | <img src="docs/screenshots/phone-questions.png" width="200" alt="To explain: recurring cash and BLIK questions" /> | <img src="docs/screenshots/phone-setup.png" width="200" alt="Family setup" /> | <img src="docs/screenshots/phone-stats.png" width="200" alt="Statistics on a phone in dark mode" /> |

## Testing – the part I care about most

I work in QA, so this project is built test-first and every layer is covered:

| Layer | Tool | What is tested |
|---|---|---|
| Domain rules | xUnit | savings forecast (median pace, one-offs left out / included back, loan end steps, manual instalments, plan line, goal month), Claude prompt (names only) and tolerant answer parsing (code fences, bad ids, unknown categories, duplicates), multi-word rule matching, median & anomaly detection (thresholds, causes), heatmap rows, 3-month trend, per-person shares, savings plan candidates, payment rhythm detection (weekly / biweekly / monthly with tolerance), questions queue, rules with amount, cash splits, categorization rules, amount & date parsing, CSV header detection, PDF line parsing, transfers between family accounts, duplicate counting (two identical coffees stay two), history limit, monthly sums, subscriptions, tips, savings simulation |
| **Generated statements** | xUnit + PdfPig | a generator writes realistic **PDF and CSV statements** of a fictional family (2 people, 4 banks, 28 months) with known totals; tests import them end to end and assert exact sums, categories and tips |
| API | xUnit + WebApplicationFactory | forecast (holiday as one-off, loan end, manual instalment, plan, validation), Claude flow end to end (prompt without amounts → answer → preview → rules), statistics (July vacation found as anomaly, both people), savings plan choices, questions found in the family data, answers with rules applied to the next statement, splits and undo, family setup, import per person (PDF/CSV/mapping), overlapping statements, operations older than the limit, per-person view, validation errors, rules, account deletion – each test on its own SQLite file with a fixed “today” |
| UI end to end | **Playwright** | family onboarding, uploads the generated PDF/CSV files (including a statement split into two overlapping files) through the real UI, answers questions (weekly cash → tutoring, “leave it” for BLIK), checks statistics (anomaly, heatmap, people, savings plan that survives a reload), runs the Claude flow with a pasted answer and a manual correction, sets a loan end, a goal and a new instalment in the forecast, checks the family and per-person overview, tips, simulator, rule creation and filtering – on **desktop and phone** viewports |
| **Performance** | xUnit (`Category=Performance`) | 5 years of family data (~29 000 operations): every analysis step and every API view must stay fast – this test caught an O(n²) own-transfer matcher (1.8 s → 13 ms) |
| CI | GitHub Actions | every push runs all of the above; the Playwright HTML report is published to [GitHub Pages](https://pawelosinskii.github.io/budget-insights/) |

The sample statements live in [`samples/`](samples) – and a test fails if they ever drift from the generator.
A few real bugs these tests caught while building: `Pizzeria` not matching the `pizza` rule, and a number in a PDF
description (`STACJA 77`) merging with the amount column (`77 200,00`), amounts over 999 without a thousands separator
(`6200,00`) being skipped in PDFs, identical same-day purchases being treated as duplicates, and an unescaped quote in a merchant
name (`RESTAURACJA "U KOWALA`) silently swallowing the rest of a CSV file – now a regression test.

## Stack

| | |
|---|---|
| Backend | .NET 10, ASP.NET Core minimal API, EF Core + SQLite (migrations) |
| PDF | [PdfPig](https://github.com/UglyToad/PdfPig) – text extraction and test PDF generation |
| Frontend | React 19 + TypeScript + Vite; charts drawn by hand in SVG (no chart library), light & dark mode |
| Tests | xUnit, WebApplicationFactory, Playwright |

```
src/Domain     – pure C#: categories & rules, CSV/PDF parsing, monthly analysis, insights
src/Api        – minimal API, SQLite, PDF text extraction
tools/Samples  – generator of fictional bank statements (PDF/CSV) used by tests and the demo
web            – React UI
tests/Tests    – unit + API tests
e2e            – Playwright tests (desktop + phone)
```

## Run it locally

Requirements: .NET SDK 10, Node.js 22.

```powershell
.\start.cmd          # builds the UI if needed and opens http://localhost:5080
```

Your data is stored in `%LOCALAPPDATA%\BudgetInsights\budget.db` (outside the repo). The app listens only on `localhost`
and makes no network calls. Statement files (`*.pdf`, `*.csv`, `*.xlsx`) and `dane-prywatne/` are git-ignored – only the
fictional samples in `samples/` are committed. Step-by-step guide (Polish): [docs/instrukcja.md](docs/instrukcja.md).

```powershell
dotnet test                       # unit + API tests
cd e2e; npm ci; npx playwright test   # E2E (uses installed Edge locally, Chromium in CI)
```

## About

Designed and tested by [Paweł Osiński](https://github.com/PawelOsinskii), QA engineer. Built with AI-assisted development
([Claude Code](https://claude.com/claude-code)) – I own the product decisions, the review and the quality.

MIT License.
