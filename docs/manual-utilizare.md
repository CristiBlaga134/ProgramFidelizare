# Manual de utilizare

Acest manual este scris pentru personalul magazinului. Nu presupune cunoștințe
tehnice.

---

## 1. Prima pornire

La prima deschidere, programul vă conduce prin doi pași.

### Pasul 1 — magazinul și administratorul

- **numele magazinului** și **numele programului de fidelizare** — apar pe ecrane
  și pe fereastra de autentificare;
- **contul de administrator** — numele dumneavoastră și parola.

Numele este unul singur: cu el vă autentificați și tot el apare în rapoarte și în
jurnal. Scrieți-l cum vreți să fie citit — „Cristian Popescu", nu „cristi".
Spațiile și diacriticele sunt permise.

Parola trebuie să aibă cel puțin 8 caractere, cu cel puțin o literă și o cifră.

> **Important:** la prima autentificare, administratorul primește un **cod de
> recuperare**. Scrieți-l pe hârtie și păstrați-l într-un loc sigur: este calea
> prin care își poate pune altă parolă dacă o uită. Vedeți „Parole uitate”, mai jos.

### Pasul 2 — conturile personalului

Aici creați conturile cu care se lucrează efectiv: casierii și, dacă e cazul,
responsabilii. Completați numele, rolul și parola, apoi apăsați **Adaugă contul**.
Puteți adăuga oricâte, unul după altul — fiecare apare în lista de sub formular.

Ca și la administrator, numele este unul singur. „Ana Popescu" este și numele cu
care se autentifică, și cel care va apărea în dreptul fiecărei vânzări făcute de ea.

> **Contul de administrator nu este contul de lucru.** El configurează programul.
> Dacă toată lumea lucrează cu el, jurnalul va scrie „Administrator” la fiecare
> vânzare și la fiecare corecție de puncte, iar întrebarea „cine a făcut asta?”
> rămâne fără răspuns.

Puteți sări peste acest pas — programul vă avertizează, iar pe ecranul Casă
rămâne o bandă portocalie până când creați primul cont de lucru. Conturile se pot
crea oricând și mai târziu, din **Administrare → Utilizatori**.

Baza de date se creează automat, la prima pornire:

- dacă programul a fost **instalat** cu programul de instalare, în
  `C:\ProgramData\ProgramFidelizare`, un folder comun tuturor utilizatorilor
  Windows ai calculatorului;
- dacă folosiți **doar executabilul**, copiat într-un folder, într-un subfolder
  numit `date`, lângă program.

Calea exactă apare oricând în **Administrare → Sistem**.

---

## 2. Conturi și roluri

Fiecare persoană care lucrează cu programul trebuie să aibă propriul cont.
Nu este birocrație: programul reține cine a înregistrat fiecare vânzare, cine a
acordat fiecare recompensă și cine a modificat solduri. Cu un cont comun,
această informație nu ar valora nimic.

| Rol | Ce poate face |
|---|---|
| **Casier** | Caută și înscrie clienți, înregistrează vânzări cu sau fără reducere, face retururi, își anulează ultimul bon, schimbă telefonul sau e-mailul unui client. |
| **Responsabil** | În plus: lista și fișa clienților, rapoartele, corecții de puncte, anularea oricărui bon, recompensele, campaniile, exportul datelor unui client. |
| **Administrator** | În plus: regulile, nivelurile, câmpurile de client, identitatea, conturile personalului, copiile de siguranță, importul și exportul, anonimizarea clienților. |

Regula din spate: **casierul** servește, **responsabilul** corectează și supraveghează,
**administratorul** configurează. O regulă schimbată din greșeală atinge toți clienții,
de aceea este doar la administrator.

Conturile se creează **oricând**, nu doar la prima pornire. Aveți trei drumuri
către ele:

- la **pasul 2** al primei porniri;
- din butonul **„Conturile personalului”**, în colțul din stânga jos, sub numele
  dumneavoastră — vizibil doar pentru administrator;
- din **Administrare → Utilizatori → Cont nou**.

Toate trei duc în același loc. Acolo puteți adăuga oricâte conturi, oricând:
un casier nou angajat, un coleg care intră în tură, un responsabil de schimb.
Tot de acolo se modifică rolul cuiva, se dezactivează un cont când persoana
pleacă și se resetează parolele uitate.

> **Doi angajați cu același nume.** Numele trebuie să fie unic, fiindcă este și
> cel de autentificare. Dacă aveți două Ana Popescu, a doua va fi „Ana Popescu 2"
> sau „Ana P. tura 2" — programul refuză duplicatul și vă spune de ce.

Ce vede fiecare rol în meniul din stânga:

| Rol | Meniu |
|---|---|
| **Casier** | Niciun meniu: lucrează doar pe ecranul Casă |
| **Responsabil** | Casă, Clienți, Rapoarte, Administrare — doar filele Recompense și Campanii |
| **Administrator** | Tot |

### Parole uitate

**Casierul sau responsabilul** se adresează administratorului, care deschide
Administrare → Utilizatori, alege contul și apasă **Resetează parola**. La
următoarea intrare, persoana este obligată să își aleagă o parolă proprie, ca
parola stabilită de altcineva să nu rămână în folosință.

**Administratorul** folosește codul de recuperare:

1. În ecranul de autentificare apasă **Am uitat parola**.
2. Scrie codul de 16 caractere și parola nouă. Cratimele și literele mici sau
   mari nu contează.
3. Intră cu parola nouă. Codul folosit nu mai merge, iar programul arată altul,
   care trebuie notat în locul lui.

Codul apare la prima autentificare a administratorului și intră în folosință abia
după **Am notat codul → Folosește acest cod**. Cu **Mai târziu**, programul îl
propune din nou la următoarea intrare. Dacă hârtia s-a pierdut, se face un cod nou
din **Administrare → Utilizatori → Codul meu de recuperare**; cel vechi încetează.

> **Cine are codul poate intra ca administrator.** Nu îl țineți lângă casă și nici
> într-un fișier pe calculatorul din magazin.
>
> Dacă se pierd și parola, și codul, iar alt administrator nu există, contul nu se
> mai poate recupera. De aceea este bine să existe **doi administratori**, de
> exemplu patronul și cine se ocupă de program: fiecare îi poate reseta celuilalt
> parola.

---

## 3. Ecranul Casă — activitatea de zi cu zi

Este ecranul pe care îl veți folosi aproape tot timpul. Urmează conversația cu
clientul, câte o întrebare pe rând.

### „Aveți cont la noi?”

**Da.** Clientul vă spune telefonul sau e-mailul, iar dumneavoastră apăsați Enter:

- **telefonul** — merge și cu spații: `0722 123 456` și `0722123456` sunt același
  număr;
- **e-mailul** — literele mari sau mici nu contează;
- **numele**, dacă nu și le amintește — diacriticele nu contează. `taranu gheorghita` găsește clientul
  `Țăranu Gheorghiță`. Dacă sunt mai mulți, îl alegeți din listă.

**Nu**, sau programul nu l-a găsit: apăsați **Nu are cont. Facem unul acum**. Ce ați
scris deja, de exemplu telefonul, rămâne completat. Vedeți secțiunea 4.

### „Vreți să folosiți punctele?”

Apar numele clientului, punctele lui și doar reducerile pe care le poate folosi.
Este ales din start **Nu acum**, deci dacă nu vrea, treceți direct la bon.

Dacă vrea, apăsați pe reducerea aleasă. Vă puteți răzgândi oricând până la
înregistrare: **punctele se scad abia odată cu bonul**. Dacă întrebarea nu apare,
clientul nu are încă destule puncte, iar jos scrie câte îi mai trebuie.

### Bonul

1. Scrieți **totalul bonului**, înainte de reducerea din puncte. Merg și virgula, și
   punctul: `199,90` și `199.90` înseamnă același lucru.
2. Programul arată **cât se încasează** și câte puncte primește clientul.
3. Dacă a ales o reducere, o bandă albastră vă amintește să o treceți **și pe casa de
   marcat**, unde programul nu ajunge. Pentru un produs gratuit, banda spune ce să
   predați.
4. Apăsați **Înregistrează** sau Enter.

Apare **„Gata. Maria are acum 155 de puncte.”**, iar ecranul așteaptă deja următorul
client.

> Dacă magazinul a dat deja o reducere comercială, scrieți totalul de după ea.
> Punctele se calculează pe suma efectiv încasată, deci reducerea din puncte nu
> aduce puncte noi.

Câteva lucruri bune de știut:

- **Clientul s-a răzgândit și pleacă.** Apăsați **Alt client**. Nu s-au scăzut puncte
  și nu rămâne nimic pe ecran pentru cel de după el.
- **Clientul și-a schimbat numărul?** Apăsați **Schimbă telefonul sau e-mailul**, sub
  numele lui. Restul datelor le modifică responsabilul.
- **Banda verde** apare în preajma zilei de naștere. **Dă punctele** acordă bonusul,
  o singură dată pe an.
- **Textul portocaliu** spune că expiră puncte în curând. Spuneți-i clientului.
- **Un produs gratuit, fără cumpărături:** alegeți produsul, lăsați totalul gol și
  apăsați **Dă doar produsul**.

### „Am greșit”

Ați scris 2500 în loc de 250, sau ați uitat reducerea? După înregistrare, jos apare
**ultimul bon** făcut de dumneavoastră, cu butonul **Am greșit**.

1. Apăsați **Am greșit** și confirmați. Punctele clientului revin la cât erau înainte
   de bon, inclusiv cele folosite pentru reducere.
2. Bonul se întoarce pe ecran, cu suma și reducerea de dinainte. Corectați ce era
   greșit și apăsați din nou **Înregistrează**.
3. Dacă greșit era clientul, apăsați **Alt client** și căutați-l pe cel corect.

> Dacă bonul fiscal a fost deja scos, corectați-l și pe casa de marcat. Programul nu
> ajunge acolo.

Butonul merge **10 minute** (se schimbă din Administrare → Reguli) și doar pentru
**ultimul** bon, făcut din contul dumneavoastră. Mai târziu, sau pentru un bon mai
vechi, corectura o face responsabilul din fișa clientului.

---

### Clientul returnează produse

Butonul **„Retur”**, sus în dreapta:

1. Căutați clientul după **telefon, e-mail sau nume**. Dacă era deja pe ecran, pasul
   acesta se sare.
2. Alegeți **bonul** din lista lui. Este ales din start cel mai nou.
3. Introduceți **valoarea produselor returnate**, așa cum apare pe documentul de
   retur al casei de marcat. Dacă se returnează tot, apăsați **„Tot bonul”**.
   Sub sumă vedeți dinainte câte puncte se vor retrage.
4. Scrieți **motivul** (ce s-a returnat, numărul documentului de retur) și apăsați
   **„Înregistrează returul”**.

Câteva lucruri bune de știut:

- Punctele se retrag **proporțional** cu suma returnată. Dintr-un bon de 1000 de
  lei cu 100 de puncte, un retur de 400 de lei retrage 40 de puncte.
- Se pot face **mai multe retururi pe același bon**, câte unul la fiecare vizită
  a clientului, până la valoarea bonului. Împreună nu retrag niciodată mai multe
  puncte decât s-au acordat.
- Suma returnată **iese și din rulajul pentru nivel**: un client nu rămâne Gold
  pe bani returnați.
- Dacă clientul a cheltuit deja punctele, soldul coboară la zero, dar nu devine
  negativ, iar programul vă spune câte puncte nu au mai putut fi retrase.
- Returul îl poate face **orice cont, inclusiv casierul**, ca un client să nu
  aștepte responsabilul. Numele celui care a făcut returul rămâne în istoricul
  clientului și în jurnalul de operațiuni.
- Dacă magazinul trece numerele de bon (bifa din Administrare → Reguli), returul
  se poate căuta și direct după numărul bonului.

---

## 4. Înscrierea unui client nou

Pe ecranul Casă, apăsați **Nu are cont. Facem unul acum**. Sunt trei câmpuri:

- **Nume** și **Prenume**;
- **Telefon sau e-mail** — unul singur ajunge, dar este obligatoriu: după el găsiți
  clientul data viitoare.

Bifați **Vrea să primească oferte** doar dacă a fost de acord. Punctele și
reducerile funcționează și fără.

Apăsați **Fă contul**. Clientul primește bonusul de bun venit și treceți direct la
bonul lui.

- **Există deja un cont cu telefonul sau e-mailul acesta.** Programul vă spune al cui
  este. **Folosește contul acela** îl deschide. Același e-mail poate fi al altcuiva
  din familie, deci puteți face și un cont nou; telefonul este unic.
- **Mai multe detalii** deschide formularul complet: ziua de naștere (necesară pentru
  bonusul aniversar), observații și câmpurile magazinului. Cele
  obligatorii apar și în formularul scurt.

---

## 5. Ecranul Clienți

Pentru responsabil și administrator.

Lista completă, cu nivel, puncte, rulaj și data ultimei cumpărături.

Dublu clic pe un rând deschide **fișa completă**, unde găsiți:

- situația curentă și rulajul;
- toate **cumpărările**;
- toate **recompensele acordate**;
- **istoricul punctelor** — fiecare mișcare, cu data, motivul, soldul rezultat și
  operatorul.

Fila „Istoricul punctelor” este răspunsul la întrebarea *„de ce am atâtea
puncte?”*. Arată tot drumul, nu doar rezultatul.

Butonul **„Retur din cumpărarea selectată”** face același retur ca pe ecranul
Casă, pornit de la rândul ales în fila „Cumpărări”. Coloana „Stare” arată cât s-a returnat din fiecare bon.

### Datele personale ale clientului

Clienții au dreptul să afle ce date păstrați despre ei și să ceară ștergerea lor.
Ambele cereri se rezolvă din fișa clientului.

- **Exportă datele clientului** (responsabil sau administrator) — salvează un
  fișier text cu tot ce se păstrează despre client: datele personale, acordul de
  marketing, câmpurile proprii, soldul, cumpărăturile, recompensele și istoricul
  punctelor. Fișierul se poate tipări sau trimite clientului.
- **Anonimizează clientul** (doar administrator) — șterge definitiv numele,
  telefonul, e-mailul, data nașterii, observațiile și câmpurile proprii,
  inclusiv din jurnalul de operațiuni. Punctele rămase se anulează.
  Cumpărăturile rămân în rapoarte, dar fără nume, ca cifrele magazinului să nu se
  schimbe. Programul cere confirmare și un motiv, de exemplu „Cererea clientului
  din 26.10.2026”. Nu scrieți numele clientului în motiv: motivul rămâne în jurnal.

> Anonimizarea nu se poate anula. Dacă clientul vrea și o copie a datelor,
> exportați-le **înainte**. Copiile de siguranță mai vechi îl mai conțin până la
> ștergerea lor automată, după numărul de zile stabilit în Administrare → Sistem.

### Corecții și anulări

- **Corecție de puncte** — adaugă sau scade puncte manual. Motivul este
  obligatoriu și rămâne în istoric.
- **Anularea unei cumpărări** — selectați rândul în fila „Cumpărări”, apoi
  apăsați butonul. Punctele acordate se retrag. Dacă între timp clientul le-a
  cheltuit, soldul coboară la zero, dar nu devine negativ — programul vă
  avertizează câte puncte nu au putut fi retrase. Dacă pe bon s-a folosit o
  reducere din puncte, punctele ei se întorc singure. Excepție fac bonurile
  înregistrate înainte de versiunea 1.3: acolo anulați și recompensa, separat.
- **Anularea unei recompense** — punctele se întorc în pachetele din care au fost
  luate, cu datele lor originale de expirare. Punctele ale căror pachete au
  expirat între timp nu se mai restituie, iar programul vă spune câte au fost.

---

## 6. Ecranul Rapoarte

Pentru responsabil și administrator.

Sus alegeți **perioada**: ziua curentă, ultimele 7 sau 30 de zile, luna sau anul. Se
deschide pe ultimele 30 de zile. Tot ce urmează, până la „Starea programului”, este
pentru perioada aleasă.

**Cifrele perioadei** — încasări, număr de bonuri, bon mediu, puncte acordate, puncte
folosite, puncte expirate.

**Graficul mare** arată fiecare zi. Din colțul lui comutați între **Încasări**,
**Bonuri** și **Clienți noi**. Pentru ziua curentă se vede pe ore, iar pentru an, pe
luni. Treceți cu mouse-ul peste o coloană ca să vedeți cifra exactă.

**Puncte acordate și folosite** — dacă linia violet este mereu mult deasupra celei
portocalii, clienții strâng puncte, dar nu le folosesc. Merită să li se amintească.

**Media încasărilor pe zi** — ce zi a săptămânii merge cel mai bine. Ajută la
stabilirea turelor și a campaniilor. Apare la perioade de cel puțin două săptămâni.

**Recompense folosite** — ce reduceri cer clienții cel mai des.

**Tabelul pe zile** — aceleași cifre, zi cu zi, cu bonul mediu și reducerile date.

**Clienți cu cel mai mare rulaj** — cine merită atenție specială.

**Starea programului** — câți clienți sunt înscriși, câți au cumpărat în
ultimele 90 de zile, câte puncte nefolosite există și distribuția pe niveluri.

> „Puncte nefolosite” arată și o valoare în lei. Este suma pe care magazinul o
> datorează clienților sub formă de reduceri viitoare. Merită urmărită: dacă
> crește necontrolat, regulile sunt prea generoase.

**Operațiuni recente** — jurnalul corecțiilor, anulărilor și modificărilor de
reguli, cu autorul fiecăreia.

---

## 7. Ecranul Administrare

Responsabilul vede aici doar **Recompense** și **Campanii**. Restul filelor sunt ale
administratorului.

### Reguli

Tot ce ține de mecanica programului:

| Setare | Ce înseamnă |
|---|---|
| Lei pentru un punct | Cu 10, un bon de 250 lei aduce 25 de puncte. |
| Valoarea minimă a bonului | Sub această sumă nu se acordă puncte. Zero = fără prag. |
| Valoarea unui punct | Folosită pentru estimările afișate și pentru calculul sumei datorate. |
| Prag minim de revendicare | Sub acest sold nu se poate revendica nimic. |
| Casierul trece și numărul bonului | Nebifat la început. Bifat, la casă apare încă un câmp, iar programul observă un bon trecut de două ori. |
| Câte minute merge butonul „Am greșit” | Cât timp casierul își anulează singur ultimul bon. Zero = orice anulare trece prin responsabil. |
| Valabilitate (luni) | După câte luni expiră punctele. Zero oprește expirarea. |
| Avertizare înainte de expirare | Cu câte zile înainte apare avertismentul la casă. |
| Bonus la înscriere / de zi de naștere | Zero dezactivează bonusul. |
| Perioada de calificare | Pe câte luni se numără rulajul pentru nivel. Zero = tot istoricul, iar nivelul nu mai scade. |

Modificările se aplică de la următoarea operațiune. **Punctele deja acordate își
păstrează termenul de expirare stabilit atunci** — o schimbare de reguli nu
scurtează retroactiv valabilitatea punctelor deja câștigate.

### Niveluri și Recompense

**Nivelurile sunt în întregime ale dumneavoastră.** Bronze, Silver și Gold sunt
doar ce găsiți la prima pornire. Le puteți șterge și înlocui cu ale magazinului:
două niveluri, cinci, cu ce denumiri vreți — „Client”, „Client fidel”, „VIP” —
cu ce praguri și ce multiplicatori vreți.

Singura regulă: nivelul cel mai de jos trebuie să pornească de la 0, altfel un
client fără cumpărături nu s-ar încadra nicăieri.

În fila **Reguli** alegeți și **după ce se calculează** nivelul:

- **rulajul în lei** — cât a cheltuit clientul (implicit);
- **punctele acumulate** — cât a strâns, indiferent dacă le-a și folosit;
- **numărul de cumpărături** — de câte ori a venit, indiferent cât a cheltuit.

> Atenție: schimbarea bazei schimbă înțelesul pragurilor. Un prag de 1.000
> înseamnă altceva în lei decât în puncte. După ce o modificați, treceți prin
> fila Niveluri și verificați pragurile.

Dacă vreți doar să retrageți temporar o recompensă, nu o ștergeți — modificați-o
și debifați „Activă”.

### Campanii

Perioade în care punctele se acordă înmulțit. Fiecare campanie are o denumire, o
perioadă, un multiplicator și, opțional, o valoare minimă a bonului.

Exemple de folosit:

- **puncte duble de Black Friday** — perioadă de două zile, multiplicator 2;
- **luna cadourilor** — 1–31 decembrie, multiplicator 1,5;
- **marțea clienților** — o perioadă lungă, bifând doar „Marți”, multiplicator 2.

Campania se adaugă **peste** bonusul de nivel: un client Gold cu ×1,5, într-o
campanie ×2, primește de trei ori punctele de bază. La casă, casierul vede numele
campaniei și punctele exacte lângă suma de încasat.

Dacă din greșeală suprapuneți două campanii, se aplică cea mai generoasă, nu
amândouă. Este o plasă de siguranță: două campanii ×2 suprapuse ar fi însemnat
×4, adică o greșeală vizibilă abia în raportul de la sfârșitul lunii.

### Câmpuri client

Aici adăugați informațiile în plus pe care vreți să le rețineți despre clienți:
mărime preferată, oraș, stil, cum a aflat de magazin.

Fiecare câmp are un tip — text, număr, dată, da/nu sau listă de opțiuni — și
trei bife:

- **obligatoriu** — clientul nu poate fi salvat fără el;
- **căutabil** — valoarea intră în căutarea rapidă de la casă. Puteți găsi
  clientul tastând „brasov” dacă ați reținut orașul;
- **în listă** — apare ca o coloană în ecranul Clienți.

Câmpurile apar automat în formularul de client, fără nicio altă intervenție.

> Ștergerea unui câmp șterge definitiv valorile completate pentru toți clienții.
> Dacă vreți doar să nu mai apară, debifați „Câmp activ” — valorile rămân.

### Identitate

**Culoarea programului** — alegeți din paletă sau scrieți codul. Se aplică
imediat, pe tot programul, fără repornire.

**Logo** — apare în bara laterală și pe ecranul de autentificare. Imaginea se
păstrează în baza de date, deci intră automat în copiile de siguranță.

### Sistem

- **Copii de siguranță automate** — pornite de la început. Programul face o
  copie pe zi, la pornire, și o reface la închidere, ca să cuprindă tot ce s-a
  lucrat. Copiile stau în folderul `copii`, lângă baza de date, iar cele mai vechi
  decât numărul de zile ales (implicit 30) se șterg singure.
- **Al doilea folder** — alegeți o memorie externă sau un folder sincronizat
  (OneDrive, Google Drive). Copiile de lângă baza de date nu vă ajută dacă se
  strică discul. Dacă memoria externă lipsește într-o zi, copia principală se face
  oricum.
- **Copie de siguranță manuală** — salvează întreaga bază de date într-un fișier
  ales de dumneavoastră, de exemplu înainte de o schimbare mare.

> Pentru a reveni la o copie: închideți programul, redenumiți baza de date
> curentă (`fidelizare.db`) și puneți copia în locul ei, cu același nume.
- **Verifică punctele expirate acum** — se face automat la fiecare pornire.
  Butonul este util dacă programul rămâne deschis mai multe zile la rând.
- **Date demonstrative** — creează clienți inventați, ca să vedeți cum arată
  programul înainte de a avea clienți reali. Funcționează doar pe o bază goală.

### Actualizări

Când apare o versiune nouă a programului, de obicei cu o greșeală corectată, sus
apare o bandă: **„Versiunea 1.2.0 a programului este disponibilă”**. Programul
verifică la pornire și apoi la fiecare 4 ore, deci banda apare și dacă programul
stă deschis zile întregi. Apare și în ecranul de autentificare, deci actualizarea
se poate face fără să intrați în cont.

1. Apăsați **Vezi ce e nou**. Fereastra arată ce s-a schimbat.
2. Când nu e niciun client la casă, apăsați **Actualizează acum**. Programul face
   o copie de siguranță a datelor, descarcă versiunea nouă, îi verifică amprenta,
   se închide și o instalează.
3. Windows poate cere parola de administrator a calculatorului. Fără ea,
   actualizarea nu se face, iar programul rămâne deschis, ca înainte.
4. După instalare, programul pornește singur. Datele rămân neatinse.

**Mai târziu** sau **Ascunde** amână actualizarea; banda reapare la următoarea
pornire. Din **Administrare → Sistem** se poate verifica oricând cu **Verifică
acum**, sau se poate opri verificarea automată.

> Programul doar întreabă GitHub care e ultima versiune publicată. Nu trimite
> nimic despre magazin sau clienți. Fără internet, verificarea se sare și
> programul funcționează normal.

### Import de clienți

Dacă aveți deja o listă de clienți — într-un Excel, într-un caiet trecut pe
calculator sau într-un program vechi — nu trebuie să îi introduceți manual.

1. Apăsați **Salvează fișierul model**. Obțineți un CSV cu antetul corect.
2. Completați-l în Excel, păstrând prima linie neschimbată. Coloanele
   recunoscute sunt: Nume, Prenume, Telefon, Email, DataNasterii, Puncte,
   Observatii — plus câmpurile proprii, după numele lor scurt.
3. Apăsați **Importă clienți din CSV** și alegeți fișierul.

**Programul vă arată întâi ce s-ar întâmpla**, fără să scrie nimic: câți clienți
ar intra, câți ar fi ignorați și din ce motiv, ce coloane a recunoscut și pe care
le ignoră. Abia după ce confirmați se scrie ceva.

Rândurile problematice sunt raportate cu numărul liniei și sărite; restul intră
normal. Telefoanele duplicate sunt detectate atât față de
clienții existenți, cât și în interiorul fișierului.

> Clienții importați **nu** primesc bonusul de bun venit: ei existau deja înainte
> de program, iar un bonus acordat retroactiv le-ar umfla soldul. Dacă în fișier
> există o coloană `Puncte`, soldurile de acolo se preiau ca atare.

### Export de date

Trei butoane, fiecare scriind un CSV: **Clienți** (cu nivel, puncte, rulaj și
câmpurile proprii), **Cumpărături** și **Istoricul punctelor** — ultimele două pe
ultimele 12 luni.

Coloana `CodClient` este numărul intern al clientului: nu apare pe ecrane și nu
trebuie comunicat nimănui. Servește doar la potrivirea celor trei fișiere între ele.

Fișierele folosesc punct și virgulă ca separator, forma pe care Excel-ul cu
setări românești o deschide corect fără nicio conversie.

### Pornirea de la zero

Programul nu are un buton de ștergere a datelor, intenționat: într-un magazin în
funcțiune, o astfel de comandă apăsată din greșeală ar fi o catastrofă. Reluarea
de la zero se face manual, iar pașii sunt aceștia:

1. **Închideți programul.** Cât timp rulează, fișierele sunt blocate.
2. Mergeți în folderul bazei de date. Calea exactă apare în **Administrare →
   Sistem**: `C:\ProgramData\ProgramFidelizare` dacă programul e instalat,
   subfolderul `date` de lângă executabil dacă nu.
3. **Redenumiți folderul**, de exemplu în `ProgramFidelizare-vechi` sau
   `date-vechi`. Ștergeți-l doar dacă sunteți sigur că nu mai aveți nevoie de
   nimic din el — redenumirea vă lasă o cale de întoarcere.
4. Porniți programul din nou. Nu găsește baza de date, o creează pe loc și vă
   cere din nou configurarea inițială.

Ce se pierde: **toți clienții, punctele, cumpărăturile, recompensele acordate și
conturile personalului.** Ce se recreează automat: structura bazei de date, cele
trei niveluri, catalogul implicit de șase recompense și regulile implicite.

> Folderul conține baza de date, `fidelizare.db`, și uneori `fidelizare.db-wal`
> și `fidelizare.db-shm`. Mutați-le pe toate odată, nu doar pe primul — dacă
> programul a fost închis forțat, o bună parte din date poate să se afle încă în
> fișierul `-wal`, nu în cel principal.

---

## 8. Întrebări frecvente

**Am uitat parola.**
Casierul și responsabilul cer una nouă administratorului. Administratorul apasă
„Am uitat parola” în ecranul de autentificare și folosește codul de recuperare.

**Clientul nu mai știe cu ce telefon sau e-mail s-a înscris.**
Căutați-l după nume.

**Am greșit suma pe un bon deja înregistrat.**
Imediat după înregistrare, apăsați **Am greșit** pe ecranul Casă. Dacă au trecut
minutele, un responsabil anulează cumpărarea din fișa clientului, cu motiv, apoi o
înregistrați corect.

**Clientul a returnat un produs.**
Nu anulați vânzarea: folosiți butonul „Retur” de pe ecranul Casă, alegeți bonul și
scrieți valoarea produsului returnat. Se retrag doar punctele aferente.

**Clientul spune că avea mai multe puncte.**
Deschideți fișa lui, fila „Istoricul punctelor”. Acolo scrie fiecare mișcare,
inclusiv punctele expirate, cu data și motivul.

**Un client are puncte, dar programul nu îi propune nicio reducere.**
Jos scrie câte puncte îi mai trebuie. Dacă nu scrie nimic, reducerile sunt oprite,
expirate sau rezervate altui nivel: verificați-le în Administrare → Recompense.

**Se poate folosi pe două calculatoare?**
Da, dar necesită o configurare suplimentară. Vedeți secțiunea corespunzătoare
din `README.md`.

**A apărut o bandă cu o versiune nouă.**
Este o actualizare a programului. Instalați-o când nu e niciun client la casă:
**Vezi ce e nou → Actualizează acum**. Datele se copiază automat înainte.

**Un client cere să-i ștergem datele.**
Un administrator deschide fișa clientului și apasă „Anonimizează clientul”. Dacă
vrea și o copie, exportați-o înainte, cu „Exportă datele clientului”.

**Unde sunt datele?**
Într-un singur fișier: în `C:\ProgramData\ProgramFidelizare` dacă programul a
fost instalat, în folderul `date` de lângă program dacă nu. Calea exactă apare
în **Administrare → Sistem**, iar copiile automate stau în subfolderul `copii`.
