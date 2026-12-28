# Note tehnice

Documentul explică cum este construit programul și, mai ales, **de ce** a fost
construit așa. Deciziile sunt mai utile decât descrierea codului, pe care oricum
îl puteți citi.

---

## 1. Constrângerea de pornire

Cerința a fost un program autonom, livrat ca un executabil pe care magazinul îl
deschide cu dublu clic. Aceasta a determinat aproape toate deciziile:

- **.NET 10 cu WPF**, publicat *self-contained* și *single-file* — platforma
  intră în executabil, deci nu se instalează nimic pe calculatorul din magazin;
- **SQLite** ca bază de date — un fișier, fără serviciu de pornit, fără
  configurare;
- **fără dependențe externe la rulare** — nici internet, nici server.

Rezultatul este un fișier de aproximativ 60 MB.

---

## 2. Structura pe straturi

```
Fidelizare.App  (WPF)
      ↓ depinde de
Fidelizare.Core  (reguli, entități, interfețe)
      ↑ implementate de
Fidelizare.Data  (SQLite)
```

`Fidelizare.Core` nu referă nici SQLite, nici WPF. Conține entitățile, calculele
și **interfețele** către stocare (`IUnitOfWork`, `ICustomerRepository` și
celelalte). `Fidelizare.Data` le implementează.

Motivele concrete, nu teoretice:

1. **Testabilitate.** `PointsCalculator` este un set de funcții pure. Regulile de
   rotunjire, pragurile de nivel și fereastra aniversară se verifică fără bază de
   date și fără ferestre.
2. **Timpul controlabil.** Expirarea punctelor depinde de „acum”. Interfața
   `IClock` permite ca un test să avanseze 13 luni instantaneu.
3. **Trecerea la mai multe case.** Dacă magazinul crește, se schimbă
   implementarea stratului de date. Restul aplicației nu se atinge.

---

## 3. Modelul de puncte

Aceasta este partea cu cele mai multe decizii neevidente.

### Loturi, nu un sold

Soldul unui client **nu** este un câmp în baza de date. Este suma punctelor
rămase din `PointLots` — pachete de puncte, fiecare cu propria dată de expirare.

Un câmp „sold” ar fi mai simplu, dar ar fi și greșit din trei motive:

- punctele expiră individual, la un an de la acordare — un singur număr nu poate
  spune *care* puncte expiră și *când*;
- un câmp întreținut separat se poate desincroniza de istoric; o sumă calculată
  nu poate;
- la consum trebuie folosite întâi punctele care expiră cel mai devreme, ca
  clientul să nu le piardă degeaba. Fără loturi, această ordonare nu există.

### Registrul este append-only

`PointTransactions` nu se modifică și nu se șterge niciodată. Orice corecție este
o mișcare nouă, cu semn opus. Fiecare linie păstrează și soldul rezultat.

Consecința practică: la întrebarea „de ce am atâtea puncte?” se poate reconstitui
întregul drum. Într-un program care ține evidența unor beneficii cu valoare
reală, aceasta nu este o rafinare, ci o cerință.

### Evidența consumului

`PointLotConsumptions` reține din ce lot au fost luate punctele fiecărei
operațiuni de consum.

Fără această legătură, anularea unei recompense ar fi aproximativă: punctele
s-ar restitui cu o valabilitate nouă, adică clientul ar câștiga timp pe care nu
îl avea. Cu ea, restituirea se face exact în loturile originale, cu datele lor
de expirare. Punctele ale căror loturi au expirat între timp nu se restituie, iar
operatorul este informat.

### Anularea unei cumpărări

Punctele acordate se retrag întâi din lotul generat de acea cumpărare, apoi, dacă
au fost deja cheltuite, din celelalte loturi deschise, în ordinea expirării.

Dacă nici așa nu ajung, **soldul coboară la zero, dar nu devine negativ**, iar
operațiunea raportează cât nu s-a putut retrage. Un sold negativ ar bloca
clientul la casă pentru o greșeală a magazinului, ceea ce ar fi mai rău decât
pierderea contabilă.

### Returul parțial

Programul nu cunoaște produsele de pe bon, doar totalul, deci returul se
consemnează ca sumă. Fiecare retur are propria înregistrare (`PurchaseReturns`),
iar pe bon se țin totalurile: suma returnată și punctele retrase.

Punctele de retras se calculează proporțional, pornind de la **punctele efectiv
acordate**, nu de la regulile de acum: clientul păstrează
`floor(puncte acordate × rest / total)`, iar se retrage diferența față de ce fusese
deja retras. Așa multiplicatorul de nivel și campania din ziua vânzării rămân
valabile chiar dacă regulile s-au schimbat între timp, iar retururile succesive pe
același bon ajung împreună exact la punctele acordate. Funcția este
`PointsCalculator.PointsToReverseForReturn`.

Retragerea folosește aceeași cale ca anularea, inclusiv regula soldului care nu
devine negativ. Rulajul pentru nivel, totalul de la înscriere și rapoartele de
vânzări scad suma returnată. Când tot bonul a fost returnat, bonul se închide ca
anulat, ca să nu mai conteze nici la numărul de cumpărături. O anulare după un
retur parțial retrage doar punctele rămase.

Returul îl poate face și casierul, spre deosebire de anulare și de corecțiile
de puncte. Clientul vine cu produsele în programul magazinului, iar responsabilul
poate lipsi; a-l trimite acasă ar fi mai rău decât riscul. Riscul rămâne mic:
returul poate doar scădea puncte, niciodată adăuga, nu poate depăși valoarea
bonului, iar operatorul rămâne trecut pe retur și în jurnal.

Rapoartele atribuie returul zilei vânzării, nu zilei returului: vânzările unei
zile trecute pot scădea după un retur făcut mai târziu.

### Rotunjirea

Se face în jos, la fiecare pas. Un bon de 97 lei la 10 lei/punct dă 9 puncte, iar
la nivelul Silver (×1,25) dă 11, nu 12. Clientul nu primește niciodată mai mult
decât a cheltuit, iar regula se poate explica la casă într-o propoziție.

---

## 4. Deciziile din stratul de date

### Banii se păstrează ca numere întregi

Toate sumele sunt stocate în **bani**, ca `INTEGER`. SQLite nu are tip zecimal.
Dacă sumele ar fi `REAL`, un `SUM()` peste câteva mii de bonuri ar aduna erori de
rotunjire vizibile în raportul lunar. Cu numere întregi, adunarea este exactă
indiferent câte rânduri sunt.

Multiplicatorii și procentele se păstrează în miimi, din același motiv.

Un test verifică explicit acest lucru: 0,10 lei adunat de o mie de ori dă exact
100 lei.

### Unitatea de lucru și tranzacțiile

Acordarea de puncte atinge simultan `Purchases`, `PointLots` și
`PointTransactions`. `IUnitOfWork` cuprinde toate operațiile într-o tranzacție.
Dacă nu se apelează `Commit()`, tranzacția se anulează la închidere — deci
ieșirea pe o excepție lasă baza de date coerentă, fără cod special.

Tranzacțiile sunt **imediate**, nu amânate: blocajul de scriere se ia din start.
Altfel, două case care citesc și apoi scriu simultan ar putea primi eroare de
blocare la jumătatea unei operațiuni deja construite pe jumătate.

Consecința acestei alegeri este că **două unități de lucru nu pot fi deschise în
paralel pe același fir de execuție** — a doua ar aștepta după prima, care așteaptă
după apelul în curs. Fiindcă blocajul s-ar manifesta ca o înghețare de 15 secunde
urmată de o eroare obscură, `SqliteUnitOfWorkFactory` numără unitățile deschise
și aruncă imediat o excepție explicită. Greșeala a apărut efectiv în timpul
dezvoltării, într-un test; garda a fost adăugată ca urmare.

### Jurnalizarea se adaptează la locul bazei de date

Local se folosește WAL, care permite citiri în paralel cu scrierea. WAL se
bazează însă pe maparea fișierului în memorie, care nu funcționează corect peste
SMB. Când calea este pe rețea, programul detectează singur situația și trece pe
jurnalul clasic, cu `synchronous = FULL`.

**Limitare de reținut:** varianta pe rețea funcționează pentru două-trei case
dintr-un magazin. Nu este o soluție pentru un lanț de magazine — acolo ar fi
nevoie de un server de baze de date propriu-zis, ceea ce stratul de date permite
fără a rescrie aplicația.

### Copiile de siguranță

Copia se face prin API-ul de backup al SQLite, nu prin copierea fișierului. În
modul WAL ultimele scrieri pot sta încă în fișierul `-wal`, iar o copiere simplă
ar lua doar fișierul principal, adică o bază fără ultimele vânzări. Backup-ul
citește baza așa cum o vede o conexiune, deci copia este coerentă chiar cu
programul în lucru. Copia se scrie într-un fișier temporar, trecut apoi pe
jurnalul clasic și redenumit la final: o copie întreruptă nu înlocuiește una bună,
iar rezultatul e un singur fișier, ușor de mutat.

Copiile automate sunt câte una pe zi (`fidelizare-2026-10-26.db`): se fac la
pornire, dacă azi nu există încă una, și se refac la închidere. Ștergerea celor
vechi atinge doar fișierele cu acest model de nume, deci o copie manuală pusă în
același folder rămâne. Al doilea folder, opțional, primește o copie a fișierului
zilei; dacă lipsește (o memorie externă scoasă), copia principală rămâne valabilă.

### Căutarea fără diacritice

`Customers` are o coloană `SearchKey` cu numele, telefonul, e-mailul și codul
intern reunite, cu litere mici și fără diacritice.

La casă nimeni nu tastează diacritice. Fără această coloană, o căutare după
`taranu` nu ar găsi `Țăranu`, iar clientul ar fi înscris a doua oară —
ceea ce anulează rostul căutării rapide.

### Migrările

Versiunea schemei se ține în `PRAGMA user_version`. La pornire se compară cu
versiunea așteptată și se aplică doar pașii lipsă. O versiune nouă a aplicației
se copiază peste cea veche fără ca magazinul să piardă date și fără operațiuni
manuale.

Dacă fișierul are o schemă *mai nouă* decât programul, pornirea se oprește cu un
mesaj clar, în loc să scrie în structuri pe care nu le înțelege.

---

## 4b. Configurabilitatea

Cerința a fost ca magazinul să nu depindă de o versiune nouă a programului pentru
a-și schimba regulile. Consecințele în cod:

**Nivelurile au fost dintotdeauna date, nu cod.** Bronze, Silver și Gold sunt
rânduri inserate la prima pornire, nu constante. Testele din
`TierCustomizationTests` pornesc de la scheme complet diferite — cinci niveluri,
două, unul singur — și verifică faptul că întregul program le urmează.

**Pragul de nivel nu mai este o sumă.** Câmpul se numește `Threshold`, nu
`MinQualifyingSpend`, iar în baza de date `ThresholdScaled`: după ce baza de
calcul a devenit configurabilă, un nume care spune „cheltuit” ar fi fost activ
înșelător într-un program bazat pe puncte. Scalarea cu o sută este uniformă,
deci aceeași coloană ține și lei, și puncte, și număr de vizite.

**Punctele pentru nivel se numără din registru, nu din sold.** Se însumează doar
mișcările care aduc puncte, plus retragerile pentru vânzări anulate. Consumul pe
recompense rămâne în afară — altfel clientul ar coborî din nivel tocmai fiindcă
și-a folosit punctele, adică ar fi pedepsit pentru că a participat la program.

**Campaniile se combină prin maxim, nu prin produs.** Două campanii ×2 suprapuse
din neatenție ar fi însemnat ×4. Regula „se aplică cea mai generoasă” este ușor
de explicat și imposibil de transformat în accident.

**Câmpurile proprii sunt definiții în baza de date**, cu valorile într-un tabel
separat. Controalele din formular se construiesc la deschiderea ferestrei, pentru
că nu se știe dinainte nici câte sunt, nici ce tip au. Valorile primesc și o
formă normalizată, ca să intre în căutarea fără diacritice în aceleași condiții
ca numele.

**Culorile de accent se referă prin `DynamicResource`.** Prima variantă folosea
`StaticResource` și schimba culoarea direct în obiectul pensulă. Nu a funcționat:
o referință statică se rezolvă o singură dată, la încărcarea ferestrei, iar
schimbarea nu se vedea decât după repornire. Cu referințe dinamice, înlocuirea
resursei se propagă imediat în toate ecranele deschise.

**Codul intern al clientului** (`Customers.CardCode`) este un număr generat automat,
unic și diferit de `Id`. Coloana poartă numele de pe vremea când programul lucra cu
carduri; ideea a fost scoasă din interfață, fiindcă un casier care vede „Card 100000”
caută un card care nu există. Codul mai apare doar în fișierele exportate, coloana
`CodClient`, unde leagă clienții de cumpărăturile lor. La import se acceptă și vechiul
antet `CodCard`. Coloana din baza de date nu a fost redenumită: ar fi cerut o migrare
care nu aduce nimic magazinului.

Numerotarea automată ține cont doar de codurile formate din cifre și de lungimea celor
generate, deci un cod importat de forma `VIP-12` sau un cod de bare de 13 cifre nu
mută seria.

## 4ante. Un singur nume pe cont

Conturile aveau două nume: unul de autentificare, fără spații, și unul afișat în
rapoarte. Separarea este obișnuită în sistemele mari și complet nejustificată aici.

Argumentul care a decis: **autentificarea se face o dată pe tură.** Scurtimea unui
identificator de tip „ana" economisește câteva apăsări de tastă pe zi. În schimb,
rapoartele și jurnalul de audit se citesc des, iar acolo „ana" și „ana2" nu spun
nimic. Costul separării era permanent — două câmpuri obligatorii la fiecare cont
și întrebarea „care nume îl scriu la intrare” la fiecare angajat nou.

A rămas un singur nume, care se și tastează, și se citește. Are voie să conțină
spații și diacritice, trebuie să fie unic și de cel puțin trei caractere.

Consecința acceptată: doi angajați cu nume identic nu pot coexista, iar al doilea
trebuie diferențiat. Este rar și, la scara unui magazin, mai ieftin decât alternativa.

**Migrarea** (schema versiunea 3) mută numele afișat peste cel de autentificare,
fiindcă el este cel scris pentru oameni. Numele afișate nu erau însă unice, deci
la conflict câștigă primul, iar ceilalți își păstrează numele vechi de
autentificare; dacă nici acela nu e liber, se numerotează. Nimeni nu rămâne fără
un nume valid, deci nimeni nu rămâne pe dinafară după actualizare.

Cinci teste verifică migrarea pe o bază în forma veche: preluarea numelui afișat,
conturile fără nume afișat, coliziunile, dispariția coloanei și faptul că a doua
deschidere nu mai schimbă nimic.

## 4bis. Reducerea erorilor la casă

Ecranul Casă urmează conversația cu clientul, nu structura datelor: „Aveți cont la
noi?”, apoi „Vreți să folosiți punctele?” și bonul, sau clientul nou. Prima variantă
arăta tot ce știa programul despre client, inclusiv recompensele pe care nu le putea
folosi; oamenii de la casă l-au găsit prea complicat. Acum `PosViewModel` are trei
pași (`PosStep`), iar pe ecran stă doar ce ține de întrebarea curentă.

**Recompensa se acordă în aceeași tranzacție cu vânzarea** (`PurchaseRequest.RewardId`).
Înainte erau două operațiuni: punctele se scădeau la alegerea recompensei, iar
reducerea rămânea scrisă în câmpul bonului. Între ele se putea întâmpla orice: clientul
se răzgândea și rămânea fără puncte, iar reducerea lui ajungea la următorul client.
Acum ori se înregistrează amândouă, ori niciuna. Punctele aduse de bon nu pot plăti
reducerea de pe același bon.

**După vânzare ecranul se golește singur**, iar alegerea altui client pornește mereu de
la zero. Așa, bonul următor nu poate ajunge la clientul de dinainte.

**Telefonul sau e-mailul este obligatoriu la casă** (`EnrollAtCounter`), dar nu și la
import (`EnrollCustomer`): listele vechi nu au mereu datele de contact. Telefonul este
unic; e-mailul repetat doar se semnalează, fiindcă poate fi al familiei.

**Numărul bonului este opțional pe magazin** (`pos.ask_receipt_number`, implicit oprit).
Fără el se pierde protecția împotriva aceluiași bon înregistrat de două ori, dar
returul nu mai depinde de el: se alege din lista bonurilor clientului.

Legătura cu casa de marcat rămâne manuală și nu poate fi ascunsă, deci ecranul
amintește că reducerea trebuie trecută **și** acolo.

**„Am greșit” desface un singur pas** (`GetUndoableSale`, `UndoSale`): ultima operațiune
a operatorului, în intervalul `SelfVoidMinutes` (implicit 10 minute). După ce a fost
anulată, bonul de dinaintea ei nu devine și el anulabil, altfel butonul ar fi o cale de a
umbla prin istoric fără supraveghere. Dreptul se citește din baza de date, nu din
memoria ecranului, deci merge și după repornirea programului. La apăsare se verifică din
nou că ultima operațiune este tot cea arătată: același cont poate lucra pe două case.
Bonul anulat revine completat pe ecran, fiindcă de obicei e greșită o singură cifră.

**Recompensa este legată de bonul ei** prin `PointTransactions.PurchaseId`, pe mișcarea
care a consumat punctele. Coloana exista deja, deci structura bazei nu s-a schimbat.
Anularea bonului, de către casier sau responsabil, întoarce singură și punctele
folosite. Casierul nu poate anula doar recompensa de pe un bon valabil: ar rămâne o
reducere neplătită. Recompensele acordate înainte de versiunea 1.3 nu au legătura și se
anulează separat.

## 4ter. Graficele din Rapoarte

`TrendChart` este un control desenat direct, cu două forme: coloane și linii. O
bibliotecă de grafice ar fi mărit executabilul și ar fi trebuit ținută la zi pentru
două desene simple.

Datele vin din `ReportingService.GetTrend`, care numără exact ca `GetPeriodReport`. Un
test compară suma bucăților cu totalul: un grafic care nu se potrivește cu cifra de
deasupra lui nu ar mai fi crezut.

- **O singură axă.** Încasările și numărul de bonuri nu se suprapun: două scări pe
  același desen sugerează legături care nu există. Se comută între ele.
- **Culorile** graficului de puncte sunt violet și portocaliu, nu verdele și roșul din
  restul programului, pe care cine nu le distinge le-ar vedea la fel. Diferența a fost
  verificată prin calcul. Graficele cu o singură măsură folosesc culoarea magazinului.
- **Zilele fără vânzări** apar cu zero, dar orele care nu au venit încă nu apar deloc.
- **Tabelul** de sub grafice are aceleași cifre, deci nimic nu depinde de mouse.

## 4c. Schimbul de date

Importul și exportul trec prin CSV cu **punct și virgulă**, nu virgulă: în
setările regionale românești virgula este separator zecimal, iar un fișier cu
virgule ar deschide „1,50 lei” ca două coloane. Fișierele se scriu cu marcaj de
ordine a octeților, altfel Excel presupune codificarea locală și strică
diacriticele. La citire, separatorul este ghicit din linia de antet — fișierele
vin de la programe diferite, iar întrebarea „ce separator are?” este una la care
utilizatorul de multe ori nu știe răspunsul.

Importul are **două faze**: o trecere care raportează ce s-ar întâmpla, fără să
scrie nimic, și execuția propriu-zisă. Pe o listă de câteva sute de clienți, o
coloană greșit denumită se observă mult mai greu după decât înainte.

Fiecare client se înscrie în tranzacția lui, nu într-una singură pentru tot
fișierul: o linie greșită nu anulează munca celorlalte, iar raportul final spune
exact ce a intrat și ce nu.

## 4d. Actualizările

Programul livrat își caută singur versiunile noi, ca o greșeală găsită după
livrare să ajungă la magazin fără o vizită.

**Publicarea.** O etichetă `v1.2.0` pornește `release.yml`: verifică faptul că
eticheta corespunde versiunii din proiect, rulează testele, compilează
installerul, îi calculează amprenta SHA-256 și publică la Releases installerul,
fișierul `.sha256` și notele versiunii, scrise în română din mesajele
commiturilor de la eticheta anterioară. Inno Setup e fixat pe 6.7.1, versiunea pe
care a fost verificat scriptul.

**Verificarea.** La autentificare, la pornirea ferestrei principale și apoi la
fiecare 4 ore, în fundal, programul cere `/releases/latest` de la API-ul GitHub. O versiune deja
anunțată nu se anunță din nou până la repornire. Ecranul de autentificare o anunță
și el, ca o greșeală apărută chiar la autentificare să se poată corecta tot de la
distanță. Versiunile de probă și ciornele nu apar
acolo, deci nu ajung la magazine. Logica de citire și comparare stă în Core
(`ReleaseInfo`), fără rețea, și e testată. Orice eroare — fără internet, GitHub
indisponibil, răspuns neașteptat — se ignoră: verificarea se reia la următoarea
pornire.

**Instalarea.** Doar la cerere, fiindcă închide programul:

1. copie a bazei de date, `fidelizare-inainte-de-v1.2.0-….db`, în folderul copiilor;
2. descărcarea installerului și a fișierului `.sha256`; o amprentă lipsă sau
   diferită oprește totul și șterge fișierul descărcat;
3. installerul pornește cu `/SILENT /CLOSEAPPLICATIONS`; Windows cere drepturi
   de administrator, iar un refuz lasă programul deschis;
4. programul se închide fără întrebarea obișnuită de confirmare;
5. la final, installerul îl repornește cu `runasoriginaluser`, adică sub contul
   care lucra în el, nu cu drepturile de administrator ale installerului.

**Copia dinaintea migrării.** Independent de actualizator, `DatabaseSchema`
copiază baza de date înainte de orice schimbare de structură
(`fidelizare-schema3-inainte-de-actualizare-….db`). Migrările merg doar înainte,
iar o versiune veche refuză o bază mai nouă, deci reinstalarea versiunii vechi
nu e un drum înapoi; copia este. Dacă nici copia nu se poate face, migrarea nu
începe. Numele acestor copii nu au forma celor zilnice, deci ștergerea automată
nu le atinge.

**Limita de securitate.** Amprenta apără de un fișier stricat sau incomplet, nu
de un cont GitHub compromis: cine ar publica o versiune falsă ar publica și o
amprentă potrivită. Apărarea reală este autentificarea în doi pași pe contul
GitHub și, mai târziu, semnarea digitală a installerului, cu verificarea
semnăturii înainte de rulare.

## 5. Securitate

**Parolele** se păstrează ca amprente PBKDF2-HMAC-SHA256 cu 210.000 de iterații și
sare aleatorie per cont. Numărul de iterații se salvează odată cu amprenta, ca să
poată fi mărit în viitor fără invalidarea conturilor existente. Comparația se
face în timp constant.

**Nu există cont implicit.** Un cont `admin/admin` livrat în executabil ar fi
identic la toate magazinele. Primul administrator se creează la prima pornire.

**Blocarea la autentificare** se face după 5 încercări eșuate, timp de 5 minute,
și se ține în memorie, nu în baza de date: scopul este să încetinească o
încercare de ghicire în sesiunea curentă, nu să lase un casier blocat după o
repornire.

**Recuperarea parolei** funcționează fără internet, deci fără e-mail: fiecare
administrator are un cod de 16 caractere, scris pe hârtie. Alfabetul are 32 de
semne, fără 0, O, 1 și I, adică 80 de biți, prea mult pentru ghicit chiar și cu o
copie a bazei de date în mână.

- Se păstrează doar amprenta PBKDF2, ca la parole. Codul se vede o singură dată și
  devine activ abia după ce titularul confirmă că l-a notat.
- Merge o singură dată. Se anulează și când contul își pierde rolul de
  administrator sau când alt administrator îi resetează parola.
- Un cod nou din Administrare cere parola, ca un program lăsat deschis să nu
  ajungă o cale permanentă de intrare.
- Cinci coduri greșite blochează recuperarea 5 minute, separat de blocarea la
  autentificare: cine ajunge aici tocmai și-a greșit parola de câteva ori.
- Casierii și responsabilii nu au cod. Parola le-o resetează administratorul.

Amprenta stă în tabelul `Settings` (`auth.recovery.<id>`), nu într-o coloană nouă
din `Users`. Nu e locul cel mai firesc, dar structura bazei rămâne neschimbată:
o casă din rețea rămasă pe versiunea veche pornește în continuare, iar magazinul
se poate întoarce la versiunea anterioară fără să restaureze o copie.

Nu există o cheie a dezvoltatorului care să deschidă orice cont. Ar fi aceeași
problemă ca parola implicită: cine o află intră la toate magazinele.

**Rolurile** se verifică în servicii, nu doar în meniuri: `SaveRules` cere administrator,
`UpdateCustomer` cere responsabil, iar casierul poate schimba doar telefonul și e-mailul
(`UpdateContact`). Excepție fac nivelurile, câmpurile proprii și logo-ul, pe care filele
din Administrare le scriu direct; pentru responsabil, filele acelea se scot din ecran, nu
se ascund.

**Jurnalul de audit** reține corecțiile de puncte, anulările, modificările de
reguli și operațiunile pe conturi, cu autorul și valorile de dinainte și de după.

**Datele personale** (GDPR). Exportul pentru un client (art. 15) produce un
fișier text cu tot ce se păstrează despre el. Anonimizarea (art. 17) nu șterge
clientul, fiindcă cumpărăturile lui fac parte din rapoarte și din istoricul altor
calcule, ci îi șterge datele care îl identifică: nume, telefon, e-mail, data
nașterii, observații, câmpuri proprii, cod intern. Numele, telefonul, e-mailul și
codul intern se înlocuiesc și în detaliile jurnalului și în notele istoricului de
puncte, unde fuseseră scrise ca text. Punctele rămase se anulează. Telefonul și
codul intern devin libere pentru un client nou. Copiile de siguranță vechi îl
mai conțin până la ștergerea lor automată.

**Ceasul jurnalului.** Toate scrierile în jurnal folosesc ceasul aplicației
(`IClock`), nu ceasul Windows, ca testele cu timp simulat și filtrele pe perioadă
să vadă aceleași momente.

**Ce nu face programul:** nu criptează fișierul bazei de date. Cine are acces
fizic la calculator poate citi datele clienților. Pentru un magazin cu un singur
punct de lucru, protecția potrivită este cea a sistemului de operare —
BitLocker și un cont Windows cu parolă. Menționez limitarea pentru că este o
decizie conștientă, nu o omisiune.

---

## 6. Interfața

MVVM scris de mână, fără bibliotecă externă: `ViewModelBase` și `RelayCommand`
înseamnă vreo 60 de linii, iar o dependență în plus ar fi crescut executabilul
fără să rezolve ceva.

Ecranele complexe (casa) au model de vizualizare separat. Formularele simple au
logica în code-behind — `PasswordBox` oricum nu poate fi legat prin binding, din
motive de securitate.

Ecranele se construiesc la prima folosire și rămân în memorie, ca revenirea la un
ecran să regăsească ce era acolo.

**Detaliu care a costat timp:** WPF închide aplicația când se închide ultima
fereastră. Fiindcă la pornire ferestrele de configurare și de autentificare sunt,
pe rând, singurele deschise, autentificarea reușită declanșa închiderea
programului chiar în momentul în care ar fi trebuit să înceapă. Aplicația
pornește acum cu `ShutdownMode = OnExplicitShutdown` și trece la
`OnMainWindowClose` abia după afișarea ferestrei principale.

**Culoarea textului se moștenește, nu se impune.** Stilul implicit de `TextBlock`
din temă stabilește fontul și dimensiunea, dar **nu** culoarea. Motivul este o
capcană a WPF care costă timp până e găsită: un stil implicit de `TextBlock` se
aplică și blocurilor de text pe care WPF le creează singur pentru conținutul
butoanelor și al altor controale. Culoarea din stil învinge culoarea moștenită de
la control, așa că butoanele barei laterale — cărora le fusese cerut text deschis —
scriau cu culoarea închisă implicită pe fundal bleumarin, adică erau invizibile.

Culoarea implicită este acum stabilită o singură dată, pe `Window`, de unde se
moștenește normal în tot cuprinsul ferestrei. Orice control care își schimbă
culoarea textului o transmite corect conținutului său. Regula de urmat la
adăugarea de stiluri noi: pe suprafețe întunecate se setează culoarea pe *control*,
niciodată printr-un stil implicit de `TextBlock`.

**Dimensionarea ferestrelor** nu se bazează pe înălțimi fixe scrise în XAML. O
valoare care pare rezonabilă pe monitorul dezvoltatorului nu spune nimic despre
calculatorul din magazin: Windows folosește frecvent scalare de 125% sau 150%,
iar la 125% pe un ecran de 1536×864 rămân echivalentul a 652 de unități logice
utile — mai puțin decât cereau majoritatea formularelor.

Soluția are trei părți, toate necesare:

- `SizeToContent="Height"` — fereastra crește exact cât are nevoie conținutul,
  indiferent de scalare sau de dimensiunea fonturilor de sistem;
- `WindowSizing.FitToWorkArea` — leagă `MaxHeight` și `MaxWidth` de zona de lucru
  a ecranului și coboară un `MinHeight` prea mare, ca fereastra să nu ceară
  niciodată mai mult decât există. Se reaplică la `SourceInitialized`, pentru
  cazul în care se conectează un monitor cu altă rezoluție;
- un `ScrollViewer` în interior — când limita de mai sus intră în acțiune,
  conținutul rămâne accesibil prin derulare, în loc să fie tăiat.

Toate ferestrele sunt și redimensionabile. Formularele lungi au fost în plus
rearanjate pe două coloane, ca perechile firești — nume și utilizator, parolă și
confirmare — să stea alături, ceea ce scurtează formularul cu aproximativ o
treime și elimină derularea în situația obișnuită.

**Cultura** este fixată pe `ro-RO`, inclusiv `FrameworkElement.LanguageProperty`
— altfel controalele WPF ar formata datele în engleză indiferent de setările
Windows. Din același motiv, publicarea **nu** folosește
`InvariantGlobalization`, deși ar fi redus dimensiunea fișierului.

Câmpurile de sume acceptă atât virgula, cât și punctul. Pe tastatura numerică
punctul este mai la îndemână, iar dacă `199.90` ar fi citit ca 19990 lei,
greșeala s-ar vedea abia în raportul de la sfârșitul zilei.

---

## 7. Testarea

211 de teste automate, concentrate acolo unde greșelile ar costa bani:

- rotunjirea punctelor și aplicarea multiplicatorului de nivel;
- încadrarea pe niveluri, la limitele pragurilor;
- expirarea și **ordinea de consum a loturilor**;
- anularea cumpărărilor, inclusiv cazul în care punctele au fost deja cheltuite;
- anularea recompenselor și restituirea în loturile originale;
- „Am greșit”: soldul revine exact la ce era, doar ultimul bon, doar al operatorului,
  doar în interval;
- retururile parțiale: calculul proporțional, retururile succesive pe același bon,
  efectul asupra nivelului și anularea după un retur;
- copiile de siguranță: conținutul complet, o copie pe zi, ștergerea celor vechi;
- anonimizarea și exportul datelor unui client, inclusiv curățarea jurnalului;
- rolurile: ce refuză serviciile casierului și responsabilului, schimbarea telefonului
  de la casă;
- raportul filtrat pe utilizator;
- graficele: suma orelor, zilelor și lunilor dă exact cifrele perioadei, cu tot cu
  retururi, anulări și bonusuri;
- actualizările: citirea versiunii publicate, compararea versiunilor, amprenta,
  copia dinaintea migrării;
- recuperarea parolei: codul folosit o singură dată, anularea lui, blocarea după
  coduri greșite;
- fereastra aniversară, inclusiv trecerea peste 31 decembrie și 29 februarie în
  anii nebisecți;
- căutarea cu diacritice și după e-mail;
- fluxul de la casă: reducerea și vânzarea în aceeași tranzacție, ce i se propune
  clientului, clientul nou și datele de contact deja folosite;
- exactitatea sumelor după o mie de operațiuni.

Fiecare test primește o bază de date proprie, într-un fișier temporar, și un ceas
controlabil.

```powershell
dotnet test
```

Pe GitHub, `.github/workflows/build.yml` rulează testele la fiecare push și pull
request. `release.yml` pornește la o etichetă `v*`: verifică faptul că eticheta
corespunde versiunii din proiect, rulează testele, compilează installerul și îl
publică la Releases.

Interfața a fost verificată separat, prin automatizare UI: pornire, autentificare,
navigare pe toate ecranele, căutarea unui client și înregistrarea unei vânzări cu
verificarea punctelor rezultate.

---

## 8. Lucruri conștient lăsate în afară

Le enumăr ca să fie clar că lipsesc din alegere, nu din scăpare:

- **Fără tipărire de bonuri sau carduri.** Programul calculează reducerea și o
  afișează; aplicarea pe bonul fiscal rămâne manuală, la casa de marcat.
- **Fără integrare cu casa de marcat.** Ar depinde de modelul de casă din fiecare
  magazin.
- **Fără SMS sau e-mail către clienți.** Ar necesita servicii externe,
  abonamente și conformare la reguli de comunicare comercială — adică exact
  contrariul unui program autonom.
- **Fără permisiuni configurabile pe rol.** Cele trei roluri sunt fixe: casierul
  servește, responsabilul supraveghează (`CanManagePoints`), administratorul
  configurează (`CanConfigureProgram`). Pentru un
  magazin cu câțiva angajați, o matrice de permisiuni ar fi mai ușor de configurat
  greșit decât de folosit.
- **Fără sincronizare între magazine.** Vezi limitarea de la secțiunea 4.
