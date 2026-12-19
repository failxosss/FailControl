# Ověření FailControl na Windows

1. Sestavte projekt přes Build.cmd; spusťte Test.cmd. Kontrolní program nesahá na skutečný hardware.
2. Otevřete jediný portable/FailControl.exe na Windows bez nainstalovaného .NET runtime ani PresentMon. Ověřte, že měřič má správný SHA-256 a nevzniká požadavek na stažení. Zkontrolujte stabilitu a rozložení při DPI 100 %, 125 % a 150 %.
3. Porovnejte CPU a RAM s Windows Správcem úloh přibližně ve stejném čase. Vzorkovací intervaly se mohou lišit.
4. Zkontrolujte skutečné názvy komponent. Porovnejte dostupné senzory s NitroSense; některé senzory mohou být odlišné (package vs. jádro, GPU core vs. hotspot).
5. Ověřte vestavěný PresentMon a nechte běžet běžnou hru. Porovnejte 3s měření s odpovídajícím ukazatelem v aplikaci, ověřte změnu při přepnutí hry, ukončení hry a chybě oprávnění. Nikdy nezaměňujte Hz za FPS.
6. Zkontrolujte overlay v borderless/windowed režimu. Při ukončení programu nesmí zůstat spuštěný měřicí proces.
7. Ověřte, že stránka ventilátorů zobrazuje skutečné dostupné hodnoty a tlačítko otevře oficiální NitroSense. Neprovádějte neoficiální zásahy do chlazení.
8. Porovnejte napájení s ikonou baterie Windows. Testujte pouze běžné připojení/odpojení funkčního adaptéru. Neprovádějte úmyslné poruchy nebo vyvolávání přehřátí.
9. Ověřte batteryreport a vybrané systémové události v Prohlížeči událostí. Nepřístupný zdroj musí být označen jako nedostupný.
10. Ověřte náhled čištění pomocí neškodných testovacích souborů a explicitního výběru; nevybrané a systémové soubory nesmí být dotčeny.
11. Ověřte místní upozornění při změně uživatelské hranice pomocí normálních existujících teplot, ne zahříváním zařízení.
12. Zkontrolujte, že aplikace nepřistupuje k soukromým aktivitám uživatele a že se nastavení uloží až po interakci.

## Regrese 2.0.0
- Přehled: zkontrolujte karty při 100 % a 125 % DPI, změňte velikost okna.
- Napájení: načtěte existující plány, aktivujte jiný běžný plán, ověřte
  zobrazený aktivní plán a případně obnovte původní.
- Knihovna: přidejte známou lokálně instalovanou aplikaci, spusťte ji,
  odeberte zkratku; původní EXE musí zůstat na disku.
- Procesy: filtrujte názvem a PID, vybraný řádek musí připnout správný PID.
- Záznam: spusťte, vyčkejte několik vzorků, zastavte a exportujte CSV;
  testujte chybějící senzory (prázdná pole), desetinné tečky.
- Herní relace: ověřte spuštění a ukončení záznamu a overlay.
- Nastavení: přepněte interval měření, ověřte postupné uložení a obnovu.
- Spuštění s Windows: zapnout a opět vypnout; nesmí měnit jiné záznamy.
