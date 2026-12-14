# Budżet – instrukcja (po polsku)

Aplikacja działa **tylko na Twoim komputerze**. Wyciągi i baza nie trafiają do internetu ani do repozytorium
(`dane-prywatne/`, `*.db`, `*.pdf`, `*.csv` są w `.gitignore` – poza wymyślonymi przykładami w `samples/`).

## Uruchomienie

Wymagania: .NET SDK 10 i Node.js 22 lub nowszy.

```powershell
cd C:\ścieżka\do\budget-insights
.\start.cmd
```

Przy pierwszym uruchomieniu skrypt zbuduje interfejs (ok. minuty), potem sam otworzy **http://localhost:5080**.
Zamknięcie okna terminala zatrzymuje aplikację. Baza: `%LOCALAPPDATA%\BudgetInsights\budget.db`.

## Pierwsze kroki

1. **Ustawienia budżetu** – „Jedna osoba” albo „Rodzina” (imiona osób) i zakres historii (1, 2, 3 lub 5 lat; starsze operacje są pomijane).
2. **Pobierz wyciągi z banków** – najlepiej eksport historii CSV (dokładniejszy), może być też miesięczny wyciąg PDF.
   Pliki trzymaj w folderze `dane-prywatne/` w projekcie albo poza projektem.
3. **Import** – wybierz plik, nazwę konta (np. „mBank – Paweł”) i czyje to konto. Kolejne pliki tego samego konta mogą się nakładać –
   powtórzone operacje liczą się raz. Przelewy między Waszymi kontami nie są ani wydatkiem, ani wpływem.
4. **❓ Do wyjaśnienia** – odpowiedz na pytania: regularne wypłaty z bankomatu, BLIK-i do osób, nieznane firmy.
   Odpowiedź może stać się regułą (także z kwotą), więc kolejne wyciągi kategoryzują się same.
   Nieznane firmy możesz rozpoznać z **Claude**: kopiujesz polecenie (same nazwy, bez kwot), wklejasz odpowiedź, sprawdzasz podgląd.
5. **Przegląd** – miesiąc: wpływy, wydatki, bilans, kategorie, podpowiedzi „gdzie oszczędzić”.
6. **📈 Statystyki** – 12 miesięcy: nietypowe miesiące, mapa cieplna, kto na co wydaje, plan oszczędzania
   i **prognoza oszczędności** (tempo, końce rat, nowe raty, cel).

## Gdy coś się nie zgadza

- **Plik się nie wczytał albo kwoty są złe** – przy CSV pojawi się wybór kolumn (data, kwota, opis); przy PDF zapisz, który bank i co widać.
- **Zła kategoria** – zmień ją w zakładce Operacje (możesz od razu zapamiętać regułę) albo w zakładce Reguły.
- **Chcesz zacząć od nowa** – w zakładce Import usuń konta albo zamknij aplikację i usuń plik `budget.db`.
