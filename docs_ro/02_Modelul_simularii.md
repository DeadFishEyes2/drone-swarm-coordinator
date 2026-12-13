---
tags: [capitol, simulare]
---

# 2. Modelul simulării

← [[01_Introducere_si_formularea_problemei]] · Următorul: [[03_Modelarea_fizica_si_cinematica_dronelor]]

## 2.1 Un nucleu independent de motorul grafic

Toată logica (planificare, zbor, radio, luptă, identificare) trăiește într-un nucleu scris în C# fără nicio referință la motorul grafic (`namespace Patr.Core`). Avantajul este dublu:

- poate rula **în lot**, în linie de comandă, mii de misiuni simulate în câteva secunde;
- vizualizatorul 3D doar **redă** o înregistrare a evenimentelor produsă de nucleu; nu decide nimic.

Aceeași hartă a terenului și aceeași listă de elemente inamice sunt folosite de ambele părți, deci ce blochează o legătură în nucleu este un deal vizibil pe ecran.

## 2.2 Timp discret și bucla de simulare

Ceasul simulat avansează cu pasul $\Delta t = 0{,}05$ s. Numărul de pași ai unei rulări este

$$
n_{pași} = \left\lceil \frac{T_{sim}}{\Delta t} \right\rceil, \qquad T_{sim} = T_{arr} + T_{eval}
$$

cu $T_{eval} = 45$ s (evaluarea pagubelor și rutele de aprovizionare după lovitură). Pentru o misiune tipică, $T_{arr} \approx 106$ s și deci $T_{sim} \approx 151$ s, adică circa **3 020 de pași**.

Un pas execută, în ordine:

| Etapa | Ce se întâmplă |
|---|---|
| 0. Luptă | Pozițiile dronelor, acoperirea radio, focul inamic, impacturi; cererile dronelor pierdute se anulează |
| 1. Lansări | Cererile al căror moment de lansare a venit devin active |
| 2. Termene | Peste termen, o cerere este ratată; *Hard* și *Firm* se elimină, *Soft* continuă |
| 3. Bruiaj | Canalele peste $M_{disp}(t)$ sunt luate; cererile lor sunt preemptate |
| 4. Clasare | Cererile active se sortează după comparatorul strategiei |
| 5. Alocare | Cele mai bune cereri **ale căror drone au acoperire radio** primesc canalele |
| 6. Progres | Fiecare cerere deservită își reduce `Remaining` cu $\Delta t$; cele terminate se completează |

Detaliile etapelor 3–6 sunt în [[05_Legatura_radio_si_canalele_de_comunicatie]] și [[06_Razboi_electronic_si_bruiaj]]; etapa 0 în [[10_Stratul_de_lupta]].

## 2.3 Structuri de date

### Cererea de canal

O cerere este un job de timp real:

| Câmp | Semnificație |
|---|---|
| $r$ (`ReleaseTime`) | Momentul în care drona începe să aibă nevoie de canal |
| $C$ (`Duration`) | Secunde de canal necesare |
| $D$ (`Deadline`) | Termen absolut |
| clasă | *Hard*, *Firm* sau *Soft* |
| `LosesDroneOnMiss` | Dacă ratarea pierde drona (abandon, legătură pierdută) |
| `CriticalFrom` | De la acest moment cererea intră în faza critică a misiunii |
| `Weight` | Valoarea deservirii (folosită de strategia `MissionValue`) |
| `Remaining` | Timpul rămas de transmis (la pornire se adaugă $H$) |

### Clasele de termene

- **Hard**: un rezultat întârziat este inutil; cererea se elimină la termen.
- **Firm**: la fel, dar nu este critică pentru misiune.
- **Soft**: întârzierea contează ca ratare, dar cererea **continuă** să ruleze.

> [!important] Consecință folosită în [[11_Analiza_schedulabilitatii]]
> O cerere *Soft* ratată rămâne activă, cu un termen deja trecut. Într-o strategie care clasează după termen, ea va fi clasată înaintea oricărei cereri proaspete.

### Stările unei cereri

```mermaid
stateDiagram-v2
    [*] --> Pending: lansare
    Pending --> Running: alocare canal (se adaugă H)
    Running --> Pending: preemțiune / bruiaj / pierderea acoperirii
    Running --> Completed: Remaining ≤ 0
    Pending --> Missed: termen depășit (Hard/Firm)
    Running --> Missed: termen depășit (Hard/Firm)
    Pending --> Cancelled: drona pierdută
    Running --> Cancelled: drona pierdută
    Completed --> [*]
    Missed --> [*]
    Cancelled --> [*]
```

### Misiunea

O misiune reușește dacă cel puțin $\text{MinDronesSucceeding}$ din dronele ei au avut **toate** cererile completate la timp și, cu stratul de luptă, au și lovit ținta. Pentru sincronizarea loviturii:

$$
\text{MinDronesSucceeding} = \left\lfloor \frac{k + 1}{2} \right\rfloor = \left\lceil \frac{k}{2} \right\rceil
$$

(împărțire întreagă în cod). Pentru $k = 8$ rezultă **4 drone**, nu 5; documentația veche scria uneori $\lceil (k+1)/2 \rceil$, ceea ce ar da 5 și nu corespunde codului.

### Jurnalul de evenimente

Fiecare rulare poate produce un jurnal imuabil de evenimente `SimEvent` (`Release`, `Start`, `Preempt`, `Complete`, `Miss`, `Cancel`), cu momentul, cererea, drona și canalul. Vizualizatorul îl redă; identificarea țintei îl parcurge pentru a găsi imaginile ajunse la destinație ([[07_Computer_vision_si_recunoastere]]).

## 2.4 Determinism și fluxuri aleatoare izolate

O condiție esențială a comparării strategiilor este că **schimbarea strategiei sau a loviturii nu trebuie să modifice traficul de fond**. De aceea fiecare entitate are propriul generator pseudo-aleator, inițializat cu un hash al perechii (sămânță, identificator):

$$
\text{Mix}(s, d) = 7919\,s + 104\,729\,d + 17 \pmod{2^{32}}
$$

| Flux | Sămânța |
|---|---|
| Parametrii dronei $d$ (orbite, lansări, durate) | $\text{Mix}(s, d)$ |
| Locul de lansare și punctul de țintire (kamikaze, momeli de asalt) | $\text{Mix}(s, d) \oplus \text{0x2545F491}$ |
| Zarurile dronei $d$ în luptă | $\text{Hash}(s, d, 9001)$ |
| Arma inamică $a$ | $\text{Hash}(s, a, 5003)$ |
| Zgomotul detectorului pe o imagine | $\text{Hash}(s, d, \lfloor 100\,t_{captură} \rfloor)$ |
| Eroarea de pointare a gimbalului | $\text{Hash}(s, id_{cerere}, 77)$ |

Identificatorii cererilor sunt stabili: recunoaștere $100\,000 + 1000\,d + k$, fundal $200\,000 + 1000\,d + k$, lovitură $300\,000 + 10\,d + pas$. Ordinea la egalitate între strategii se rezolvă tot după identificator, deci fiecare strategie este o funcție pură și deterministă.

Un generator este „consumat” doar când o armă trage sau când un kamikaze lovește. Înainte de lovitură nu există nimic din lovitură, deci faza de recunoaștere este **identică** cu și fără ea. Pe această proprietate se sprijină execuția în două etape din [[09_Lovirea_simultana_ToT]].

## 2.5 Tipurile de drone

Modelul definește șapte tipuri. Cinci sunt folosite în scenariul principal.

| Tip | Clasă aerodinamică | Rol în simulare | Folosit |
|---|---|---|---|
| Kamikaze | multirotor FPV | Lovitură terminală | da |
| Recon | aripă fixă | Orbită și încărcare de imagini | da |
| Releu | hexacopter | Extinde acoperirea radio | da |
| Logistică | quadcopter greu | Curse de aprovizionare | da |
| Momeală | aripă delta | Atrage focul (imită Recon sau Kamikaze) | da |
| Bombardier | hexacopter greu | — | definit, nefolosit |
| Interceptor | quad aerodinamic | — | definit, nefolosit |

Parametrii de zbor ai fiecărui tip folosit sunt în [[03_Modelarea_fizica_si_cinematica_dronelor]].

## 2.6 Cele două moduri de rulare

| | Rulare în lot (`CoreRunner`) | Rulare cu vizualizator |
|---|---|---|
| Detector | Statistic calibrat | Real (YOLO), dacă serverul rulează |
| Viteză | Secunde pentru zeci de seminți | Timp real sau accelerat |
| Scop | Experimente, statistici | Demonstrație, inspecție calitativă |
| Garanție | Autoverificarea din [[09_Lovirea_simultana_ToT]] | Același jurnal de evenimente |

Instrucțiuni de reproducere în [[Anexa_D_Reproducerea_rezultatelor]].
