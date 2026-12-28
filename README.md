# Program de fidelizare

Aplicație desktop pentru Windows care gestionează un program de fidelizare într-un
magazin de haine: clienții acumulează puncte la cumpărături, urcă în niveluri și
schimbă punctele pe reduceri.

Se livrează ca **un singur fișier executabil**. Nu are nevoie de internet, de
server, de baze de date instalate separat sau de vreo procedură de instalare —
se copiază pe calculatorul din magazin și se deschide cu dublu clic.

---

## Cum funcționează programul

**Acumulare.** La fiecare bon, clientul primește un punct pentru fiecare 10 lei
încasați (valoare configurabilă). Rotunjirea se face în jos la fiecare pas: un
bon de 97 lei aduce 9 puncte, nu 10.

**Niveluri.** Clientul urcă automat în funcție de activitatea din ultimele 12
luni. **Nivelurile nu sunt fixate în program:** magazinul își definește câte
vrea, cu ce denumiri, praguri și multiplicatori vrea. Bronze, Silver și Gold sunt
doar ce găsește la prima pornire, ca să nu plece de la un ecran gol.

Baza de calcul este și ea la alegere: lei cheltuiți, puncte acumulate sau număr
de cumpărături.

**Recompense.** Punctele se schimbă pe reduceri fixe, reduceri procentuale sau
produse gratuite, dintr-un catalog editabil. O recompensă poate cere un bon
minim sau un anumit nivel.

**Expirare.** Punctele expiră după 12 luni de la acordare. Fiecare pachet de
puncte are propria dată de expirare, iar la revendicare se consumă întâi cele
care expiră cel mai devreme, ca să nu se piardă degeaba. La casă apare un
avertisment când clientul are puncte aproape de expirare.

**Retururi.** Când clientul aduce produse înapoi, se alege bonul lui din listă și
se scrie valoarea returnată. Punctele se retrag proporțional, iar suma iese și din
rulajul pentru nivel. Pe același bon se pot face mai multe retururi, până la
valoarea lui.

**Campanii.** Perioade cu acumulare accelerată: puncte duble într-un weekend,
×1,5 toată luna decembrie, puncte triple în fiecare zi de marți. Se aplică peste
multiplicatorul de nivel. Dacă mai multe se suprapun, se ia cea mai generoasă —
nu produsul lor.

**Bonusuri.** 50 de puncte la înscriere și 100 de puncte o dată pe an, în
intervalul de 7 zile din jurul zilei de naștere.

Toate valorile de mai sus se modifică din aplicație, fără recompilare.

---

## Cum se lucrează la casă

Ecranul urmează conversația cu clientul:

1. **„Aveți cont la noi?”** Dacă da, clientul spune telefonul sau e-mailul.
2. **„Vreți să folosiți punctele?”** Apar doar reducerile pe care le poate folosi.
   „Nu acum” este ales din start.
3. Se scrie **totalul bonului**. Punctele se scad abia la înregistrare, odată cu
   vânzarea, iar ecranul revine singur la prima întrebare.

Un bon greșit se anulează cu **Am greșit**, în primele 10 minute, fără responsabil.

Dacă nu are cont, i se face unul din trei câmpuri: nume, prenume, telefon sau e-mail.

---

## Ce vede responsabilul

În **Rapoarte**: încasările, bonurile și clienții noi pe zile, punctele acordate față
de cele folosite, cele mai bune zile ale săptămânii, recompensele cele mai cerute și
un tabel zi cu zi. Perioada se alege: o zi, 7 sau 30 de zile, luna, anul.

---

## Ce își configurează magazinul singur

Programul este gândit ca o platformă, nu ca o aplicație cu reguli fixe. Din
**Administrare**, fără nicio modificare de cod:

| Ce | Unde |
|---|---|
| Nivelurile: câte, cum se numesc, praguri, multiplicatori, culori | Niveluri |
| Baza de calcul a nivelului: lei, puncte sau număr de cumpărături | Reguli |
| Catalogul de recompense, cu praguri și rezervări pe nivel | Recompense |
| Campanii promoționale, pe perioade și pe zile ale săptămânii | Campanii |
| Câmpuri proprii pe fișa clientului: mărime, oraș, stil preferat | Câmpuri client |
| Logo, culoarea programului | Identitate |
| Toate regulile de acumulare, expirare și bonusuri | Reguli |
| Conturile personalului, pe trei roluri | Utilizatori |

**Import și export.** Clienții existenți se aduc dintr-un fișier CSV, cu
verificare înainte de scriere. Clienții, cumpărăturile și istoricul punctelor se
exportă în CSV, gata de deschis în Excel.

---

## Documentație

- **[Manual de utilizare](docs/manual-utilizare.md)** — pentru personalul din
  magazin: cum se lucrează la casă, cum se înscriu clienții, ce înseamnă fiecare
  ecran.
- **[Note tehnice](docs/note-tehnice.md)** — pentru cine întreține programul:
  structura codului, schema bazei de date, deciziile de proiectare și motivele
  lor.

---

## Structura soluției

```
ProgramFidelizare.slnx
├── src/
│   ├── Fidelizare.Core     Regulile programului. Fără dependențe externe.
│   ├── Fidelizare.Data     Stocarea în SQLite: schemă, migrări, repository-uri.
│   └── Fidelizare.App      Interfața WPF.
├── tests/
│   └── Fidelizare.Tests    211 de teste: motorul de puncte, fluxul de la casă, retururile, copiile, datele personale, parolele, actualizările.
└── docs/
```

Separarea nu este decorativă. `Fidelizare.Core` nu știe nimic despre SQLite și
nimic despre ferestre: conține doar entitățile, calculele și interfețele către
stocare. Din acest motiv regulile de business pot fi testate direct, fără
interfață, iar trecerea de la un singur calculator la mai multe case de marcat
înseamnă schimbarea unui singur strat.

---

## Cerințe pentru dezvoltare

- .NET SDK 10.0 sau mai nou
- Windows (interfața folosește WPF)

## Compilare și rulare

```powershell
dotnet build                                        # compilează totul
dotnet test                                         # rulează testele
dotnet run --project src/Fidelizare.App             # pornește aplicația
```

## Producerea executabilului de livrat

```powershell
dotnet publish src/Fidelizare.App -c Release -o publish
```

Rezultă `publish/ProgramFidelizare.exe`, aproximativ 60 MB, care conține și
platforma .NET și motorul SQLite. Acesta este singurul fișier care trebuie
trimis magazinului.

## Programul de instalare

Pentru magazinele care preferă o instalare obișnuită, cu scurtătură în meniul
Start și dezinstalare din Setări, există un installer făcut cu
[Inno Setup 6](https://jrsoftware.org/isdl.php):

```powershell
powershell -ExecutionPolicy Bypass -File installer\build-installer.ps1
```

Scriptul publică executabilul și compilează `installer\ProgramFidelizare.iss`.
Rezultă `installer\Output\ProgramFidelizare-Setup-<versiune>.exe`, cu versiunea
luată din proiect.

Installerul pune programul în `Program Files` și datele în
`C:\ProgramData\ProgramFidelizare`, un folder comun în care pot scrie toți
utilizatorii Windows ai calculatorului. Altfel, dacă cei din magazin intră în
Windows cu conturi diferite, fiecare ar vedea altă bază de date. Legătura o face
un `fidelizare.config` scris lângă executabil, care nu se suprascrie la
actualizare. O versiune nouă se instalează peste cea veche fără să atingă
datele, iar dezinstalarea nu le șterge.

---

## Prima pornire

La prima deschidere, programul cere numele magazinului și creează contul de
administrator. **Nu există o parolă implicită** — ar fi aceeași pentru toate
magazinele care primesc executabilul, iar cine o cunoaște ar putea modifica
solduri de puncte.

Instalat cu programul de instalare, programul își ține datele în
`C:\ProgramData\ProgramFidelizare`. Folosit doar ca executabil, baza de date se
creează într-un subfolder `date`, lângă el; dacă locul nu permite scrierea, datele
merg automat în folderul utilizatorului.

## Parole uitate

Recuperarea funcționează fără internet, deci fără e-mail.

**Casierul și responsabilul** cer o parolă nouă administratorului, care o
resetează din **Administrare → Utilizatori**. La următoarea intrare își aleg una
proprie.

**Administratorul** are un cod de recuperare de 16 caractere:

1. La prima autentificare, programul îi arată codul, de scris pe hârtie. Codul
   intră în folosință abia după ce confirmă că l-a notat.
2. Dacă uită parola, apasă **Am uitat parola** în ecranul de autentificare, scrie
   codul și își alege alta.
3. Codul merge o singură dată. La următoarea intrare primește altul.

Dacă hârtia s-a pierdut, un cod nou se face din **Administrare → Utilizatori →
Codul meu de recuperare**, iar cel vechi încetează.

În baza de date stă doar amprenta codului, ca la parole, iar cinci coduri greșite
blochează recuperarea 5 minute. Cine are codul poate intra ca administrator, deci
hârtia nu se ține lângă casă.

> Dacă se pierd și parola, și codul, iar alt administrator nu există, contul nu se
> mai poate recupera. Nu există o cheie a dezvoltatorului. Se recomandă doi
> administratori în fiecare magazin, care își pot reseta parola unul altuia.

## Copii de siguranță

Toate datele magazinului stau într-un singur fișier. Programul face singur o
copie pe zi, în subfolderul `copii` de lângă baza de date, și păstrează ultimele
30 de zile. Din **Administrare → Sistem** se poate alege un al doilea folder, de
exemplu o memorie externă sau un folder sincronizat, și se poate face oricând o
copie manuală. Copia se face prin mecanismul de backup al SQLite, deci este
completă chiar cu programul pornit.

## Versiuni noi și corecturi după livrare

Programul instalat își caută singur versiunile noi pe GitHub Releases și le
anunță printr-o bandă la pornire. Cu un clic, face o copie a datelor, descarcă
installerul, îi verifică amprenta SHA-256, se închide, se instalează și
repornește.

Pentru a trimite o corectură magazinelor:

1. Repari greșeala, cu un test care o prinde, și verifici că `dotnet test` trece.
2. Mărești versiunea în `Directory.Build.props`, singurul loc unde e scrisă:
   `1.2.0` → `1.2.1` pentru o corectură, `1.3.0` pentru funcționalități noi.
3. Faci commit, apoi urci commitul și eticheta. Eticheta se pune **după**
   commitul cu versiunea nouă, altfel publicarea se oprește la verificarea
   versiunii:

   ```powershell
   git push
   git tag v1.2.1
   git push origin v1.2.1
   ```

4. GitHub Actions rulează testele, compilează installerul și îl publică la
   Releases, cu amprenta și cu notele scrise din mesajele commiturilor. La
   următoarea pornire, programul din magazin anunță versiunea nouă.

Pentru o versiune de probă, bifează „pre-release” pe pagina ei de pe GitHub:
programele instalate nu o văd, dar se poate instala de mână pe un calculator de
test.

Actualizatorul există începând cu versiunea care îl conține: un magazin cu o
versiune mai veche trebuie actualizat o dată de mână.

## Mai multe case de marcat

Implicit programul lucrează cu o bază de date locală. Pentru două sau mai multe
case care trebuie să vadă aceiași clienți, se pune un fișier `fidelizare.config`
lângă executabil:

```
database = \\server\fidelizare\fidelizare.db
```

Programul detectează singur că fișierul este pe rețea și trece pe un mod de
jurnalizare potrivit pentru asta. Detalii și limitări în
[notele tehnice](docs/note-tehnice.md).
