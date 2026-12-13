---
tags: [capitol, planificare]
---

# 8. Planificarea resursei radio

← [[07_Computer_vision_si_recunoastere]] · Următorul: [[09_Lovirea_simultana_ToT]]

## 8.1 Cererile ca sarcini de timp real

Fiecare comunicare a unei drone este un **job** $J_i = (r_i, C_i, D_i)$ cu clasă de termen, pe care $M$ canale îl deservesc. Pentru un job se mai definesc: momentul de la care devine critic pentru misiune, $\kappa_i$ (`CriticalFrom`), și ponderea $w_i$.

### Fluxurile de trafic (scenariul complet)

| Flux | Drone | Lansare $r$ | Durată $C$ | Termen $D$ | Clasă |
|---|---|---|---|---|---|
| Încărcare imagini | 6 Recon | $t_{os} + U(0,4) + 15k$ | $U(3{,}5;\ 5{,}0)$ | $r + 25$ | Soft |
| Telemetrie | 3 relee + 4 logistică | $U(0,5) + 5k$ | $0{,}4$ | $r + 4$ | Soft |
| Autorizație de aruncare | 4 logistică | $T_{ar} - 2$ | $1{,}5$ | $T_{pl} - 4$ | Firm |
| Țintă (actualizare 1) | 8 Kamikaze | $T_l + U(0{,}3;\ 2{,}5)$ | $2{,}0$ | $r_1 + 12$ | Firm* |
| Aprobare umană | 8 Kamikaze | $T_a - U(22;\ 28)$ | $3{,}0$ | $T_a - 12$ | Firm* |
| Actualizare finală | 8 Kamikaze | $T_a - U(14;\ 18)$ | $2{,}5$ | $T_a - 6$ | Hard* |

\* Ratarea acestor cereri pierde drona (`LosesDroneOnMiss`).

Aprobarea este opțională (`RequireApproval`). Pentru dronele din unda 0, $T_a = T_{arr} - 25$.

**Greutățile** ($w$): imagini $300$; autorizație $60$; telemetria are ponderea implicită $1$; cererile kamikaze $w = V \cdot P_{kill} + 600\cdot\text{Amenințare}$ pentru ținta asignată (iar $w = 100$ în scenariul fără luptă).

### Rolul fiecărei cereri

- **Încărcarea de imagini** (Soft): una întârziată are încă valoare informativă, deci nu se aruncă.
- **Telemetria** (Soft): frecventă, scurtă, tolerantă la întârziere.
- **Actualizarea țintei** (Firm): fără coordonate, drona nu poate pleca; pierderea legăturii în $12$ s anulează lovitura.
- **Aprobarea** (Firm): cerință de reguli de angajare; o dronă fără aprobare abandonează.
- **Actualizarea finală** (Hard): ultima corecție înainte ca căutătorul să preia controlul; după $T_a - 6$ s trebuie să fi ajuns.

### Utilizarea în regim staționar

Cu $\bar C = 4{,}25$ s pentru imagini:

| Flux | Utilizare fără $H$ | Cu handover ($+0{,}2$ s/job) |
|---|---|---|
| Imagini: $6 \cdot C/15$ | $1{,}70$ | $1{,}78$ |
| Telemetrie: $7 \cdot 0{,}4/5$ | $0{,}56$ | $0{,}84$ |
| Autorizații: $4 \cdot 1{,}5/126$ | $0{,}05$ | $0{,}05$ |
| **Total fond** | **$2{,}31$** | **$2{,}67$** |

Raportat la $M = 4$: $58$–$67\%$. Pentru $M = 2$ fondul singur este deja **peste capacitate** ($2{,}67 > 2$). Analiza este reluată în [[11_Analiza_schedulabilitatii]].

## 8.2 Interfața unei strategii

O strategie este o funcție **pură** care compară două cereri:

```csharp
interface IChannelStrategy {
    string Name { get; }
    bool Preemptive { get; }                     // poate lua un canal ocupat?
    int Compare(double now, ChannelRequest a, ChannelRequest b);  // <0: a înaintea lui b
    void OnStep(double now, double dt, IList<ChannelRequest> served);
    void Reset();
}
```

Egalitățile se rezolvă după identificatorul cererii, deci rezultatul nu depinde de ordinea din colecții. Strategiile nu ating starea simulatorului.

La fiecare pas, cererile active se sortează și primele $\min(M_{disp}, n)$ **cu acoperire radio** primesc canale ([[05_Legatura_radio_si_canalele_de_comunicatie]]). Toate cele cinci strategii sunt preemptive: o cerere mai bine clasată poate lua canalul uneia în curs, care plătește din nou $H$ la repornire.

## 8.3 Cele cinci strategii

### 8.3.1 Prioritate fixă (`FixedPrio`)

Prioritate statică după tipul dronei:

$$
\text{Interceptor} \succ \text{Kamikaze} \succ \text{Recon} \succ \text{Bombardier} \succ \text{Releu} \succ \text{Logistică} \succ \text{Momeală}
$$

Comparator: rang crescător; la rang egal, moment de lansare crescător (FIFO); apoi identificator.

- *Avantaj*: lovitura este protejată; răspuns previzibil.
- *Dezavantaj*: **înfometarea** cererilor de rang scăzut; telemetria și autorizațiile de aruncare pot aștepta mult.

### 8.3.2 Cel mai apropiat termen primul (`EDF`)

$$
a \prec b \iff D_a < D_b
$$

Optimă pe un singur procesor ($\sum U \le 1$), dar pe $M > 1$ canale are patologii cunoscute: **efectul Dhall** și **efectul domino** sub supraîncărcare ([[11_Analiza_schedulabilitatii]]).

### 8.3.3 Round-Robin / TDMA (`RoundRobin`)

Cuantă $\delta = 1$ s. Comparator: cel mai demult deservit primul, $a \prec b \iff \text{LastServed}_a < \text{LastServed}_b$.

După fiecare pas, o cerere deservită își crește `SliceUsed` cu $\Delta t$; când $\ge \delta$, se resetează și ajunge la **coada** cozii: $\text{LastServed} \leftarrow t + \Delta t$.

**Costul handover-ului amplificat.** Dacă mai multe cereri concurează pentru canale, o cerere de durată $C$ cere $\lceil C/\delta \rceil$ cuante și, la cel mult o repornire per cuantă, plătește:

$$
C_{ef} \le C + \left\lceil \frac{C}{\delta} \right\rceil H
$$

De exemplu, o imagine de $4{,}25$ s: $5$ cuante, deci până la $+1{,}0$ s, adică $+23{,}5\%$. Dacă numărul cererilor active este $\le M$, nu apare preemțiune și costul dispare.

### 8.3.4 Prioritate dinamică (`DynamicPrio`)

O cerere are un moment de criticitate $\kappa$. Pentru $t \ge \kappa$ intră în **nivelul critic**, care precede întotdeauna nivelul normal; în interiorul fiecărui nivel, EDF:

```mermaid
flowchart TD
    R["a față de b"] --> C{"vreuna e critică?<br/>(t ≥ κ)"}
    C -->|"doar una"| W["cea critică e prima"]
    C -->|"ambele sau niciuna"| E["cel mai apropiat termen"]
```

În scenariul curent **doar actualizarea finală** a kamikazelor are $\kappa = r_3$ (setat la lansarea ei, deci critică de la început); toate celelalte cereri au $\kappa = +\infty$. Prin urmare, `DynamicPrio` se comportă ca EDF, cu o singură excepție: actualizările finale preced orice alt job, indiferent de termen. Această observație explică rezultatele din [[12_Experimente_si_rezultate]].

### 8.3.5 Valoarea misiunii (`MissionValue`)

Cererile critice primele, cele mai valoroase întâi; restul după valoare pe secundă de canal:

$$
\rho(a) = \begin{cases} w_a & \text{dacă } a \text{ e critică} \\[2pt] \dfrac{w_a}{\max(0{,}2;\ C_a)} & \text{altfel} \end{cases}
$$

Clasificare: $\rho$ descrescător; la egalitate, termen crescător; apoi identificator. Clasamentul folosește durata totală $C_a$, nu timpul rămas, ca două cereri egale să nu-și fure alternativ canalul la fiecare pas.

Valori tipice ale $\rho$ pentru cereri necritice, cu stratul de luptă:

| Cerere | $w$ | $C$ | $\rho$ |
|---|---|---|---|
| Aprobare spre un tanc | $2000 \cdot 0{,}5 + 600 \cdot 0{,}3 = 1180$ | $3{,}0$ | $\approx 393$ |
| Imagine Recon | $300$ | $4{,}25$ | $\approx 71$ |
| Autorizație de aruncare | $60$ | $1{,}5$ | $40$ |
| Telemetrie | $1$ | $0{,}4$ | $2{,}5$ |

Deci ordinea este: lovitura, recunoașterea, logistica, telemetria. **Fără luptă**, toate cererile kamikaze au $w = 100$ și $\rho = 100/3 \approx 33 < 71$: imaginile Recon le depășesc, ceea ce explică performanța slabă a strategiei în acel scenariu ([[11_Analiza_schedulabilitatii]]).

## 8.4 Rezumat comparativ

| Strategie | Cheia de clasare | Cunoaște lovitura? | Risc principal |
|---|---|---|---|
| FixedPrio | tipul dronei | indirect (rang) | înfometarea rangurilor joase |
| EDF | termenul absolut | nu | cereri Soft întârziate precedă loviturile |
| RoundRobin | cel mai demult deservit | nu | handover amplificat, dezordine de termene |
| DynamicPrio | nivel critic + termen | doar cererea finală | ca EDF pentru restul |
| MissionValue | valoare pe secundă | da, prin $w$ | depinde de calitatea ponderilor |

## 8.5 Preemțiune și inversare de prioritate

În model nu există resurse blocante (mutex), deci **inversarea de prioritate clasică** nu apare. Ce există:

- **Preemțiunea cu cost**: fiecare întrerupere costă $H$.
- **Variante nepreemptive** (parametrul `Preemptive = false`): o cerere în curs își păstrează canalul până termină. Aici apare o formă de blocare: o cerere de rang scăzut, deja pe canal, poate întârzia una critică cu cel mult $\max C \approx 5$ s.

Strategiile folosite în experimente sunt toate preemptive.
