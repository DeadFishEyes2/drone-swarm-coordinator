---
tags: [capitol, tot]
---

# 9. Lovirea simultană (Time-on-Target)

← [[08_Planificarea_resursei_radio]] · Următorul: [[10_Stratul_de_lupta]]

## 9.1 Conceptul

**Time-on-Target** este o doctrină în care mai multe mijloace pornite din locuri diferite, pe drumuri de lungimi diferite, ajung la țintă **în aceeași secundă** $T_{arr}$. Scopul:

1. **Saturarea apărării punctuale**: tunurile antiaeriene au un număr finit de canale de urmărire și un ciclu de angajare; sosirea simultană le depășește capacitatea.
2. **Eliminarea timpului de reacție**: sosirile eșalonate lasă inamicul să se adăpostească după primul impact.

Prețul este un **vârf de trafic radio** la stație: toate cele $k$ drone cer aprobări și corecții în aceeași fereastră scurtă dinaintea loviturii.

## 9.2 Cronologia misiunii

Valori tipice (20 de seminți, relee planificate, EDF, $M = 4$):

```mermaid
gantt
    dateFormat  X
    axisFormat  %s
    section Recunoaștere
    Relee spre stații            :0, 12
    Recon spre orbită            :0, 33
    Încărcare imagini (2 priviri):33, 46
    section Lovitură
    Cerere țintă și plecare      :46, 62
    Zbor kamikaze                :46, 106
    Aprobări și actualizări finale :78, 100
    Impact (T_arr)               :106, 107
    section Evaluare
    Evaluare, aprovizionare      :106, 151
```

| Moment | Eveniment |
|---|---|
| $0$ | Start; relee și Recon deja în zbor |
| $\approx 33$–$46$ s | Primele două seturi de imagini ajung la stație |
| $T_c \approx 46$ s | Ținta confirmată ($c \ge 0{,}95$) |
| $T_l = T_c$ | Lansarea kamikazelor; cererea 1 (actualizare țintă) |
| $T_{arr} - 28 \ldots T_{arr} - 22$ | Aprobările |
| $T_{arr} - 18 \ldots T_{arr} - 14$ | Actualizările finale |
| $T_{arr} - 6$ | Termenul final: după el, căutătorul preia |
| $T_{arr} = T_c + 60 \approx 106$ s | Impact |
| $T_{arr} + 45 \approx 151$ s | Sfârșitul simulării |

Prima undă (suprimarea apărării antiaeriene) sosește cu $25$ s mai devreme; cererile ei sunt deplasate cu $-25$ s.

## 9.3 Cele trei transmisii ale unui kamikaze

| Pas | Lansare | Durată | Termen | Clasă | Consecința ratării |
|---|---|---|---|---|---|
| 1. Țintă | $T_l + U(0{,}3;\ 2{,}5)$ | $2{,}0$ | $r_1 + 12$ | Firm | abandon: nu poate pleca |
| 2. Aprobare | $T_a - U(22;\ 28)$ | $3{,}0$ | $T_a - 12$ | Firm | abandon: fără autorizare |
| 3. Finală | $T_a - U(14;\ 18)$ | $2{,}5$ | $T_a - 6$ | Hard | drona rata ținta și se pierde |

Cererea 3 are $\kappa = r_3$ (critică de la lansare). Detalii de comportament în [[04_Algoritmi_de_ghidare_si_control]].

## 9.4 Sosirea simultană

Viteza fiecărei drone este calculată din distanță și timpul impus ([[04_Algoritmi_de_ghidare_si_control]]):

$$
v_i = \frac{\lVert \mathbf{P}_{a,i} - \mathbf{P}_{s,i} \rVert}{T_{a,i} - T_l}
$$

Pentru unda principală $T_{a,i} - T_l = 60$ s, pentru unda de suprimare $35$ s. Rezultă $v \in [8{,}3;\ 14{,}4]$ m/s, respectiv $[14{,}3;\ 24{,}7]$ m/s.

Sincronizarea este exactă în planul de zbor. Ceea ce o poate strica este **comunicația**: o dronă care ratează o cerere vitală, sau este doborâtă, iese din lovitură.

## 9.5 Fereastra critică și blocajul de comunicații

În intervalul $[T_{arr} - 28,\ T_{arr} - 6]$ (lung de $22$ s) cererile de lovitură ale unei unde de $k_w$ drone cer, cu handover:

$$
D_{lov} = k_w \,\bigl[(3{,}0 + H) + (2{,}5 + H)\bigr] = 5{,}9\, k_w \ \text{canal-secunde}
$$

| $k_w$ | $D_{lov}$ | $M = 4$ (88) | $M = 3$ (66) | $M = 2$ (44) |
|---|---|---|---|---|
| 6 (unda principală, plan Balanced) | $35{,}4$ | $40\%$ | $54\%$ | $80\%$ |
| 8 (o singură undă) | $47{,}2$ | $54\%$ | $72\%$ | $107\%$ |

(Valorile în paranteză sunt capacitatea $22 M$.) La $M = 2$, o undă de $8$ nu încape nici dacă nu ar mai exista alt trafic. Pe lângă lovitură, fondul adaugă în aceeași fereastră circa $22 \cdot 2{,}67 \approx 59$ canal-secunde, astfel încât cererea totală depășește capacitatea la $M = 4$. Analiza completă este în [[11_Analiza_schedulabilitatii]].

Dacă ținta nu este confirmată, $T_c$ nu există și lovitura nu are loc.

## 9.6 Execuția în două etape

### Problema

Timpul sosirii depinde de confirmare, iar confirmarea depinde de ce imagini ajung prin canale, deci de planificare:

$$
T_{arr} = T_c + 60, \qquad T_c = f(\text{planificarea traficului de recunoaștere})
$$

Pare o dependență circulară care ar cere iterație sau o simulare nedeterministă.

### Soluția

`Missions.TimeOnTarget` rulează **două simulări**:

```mermaid
sequenceDiagram
    participant M as Missions
    participant S1 as Etapa 1: doar recunoaștere
    participant CV as Detector
    participant S2 as Etapa 2: misiunea completă
    M->>S1: scenariu cu sosire = NaN
    Note over S1: doar Recon, telemetrie, relee
    S1->>CV: imaginile încărcate cu succes
    CV-->>M: T_c (c ≥ 0,95), sau niciodată
    M->>M: T_l = T_c, T_arr = T_c + 60
    M->>S2: scenariu complet cu T_arr
    S2-->>M: jurnal și metrici finale
```

1. **Etapa 1**: scenariul se construiește fără kamikaze. Se rulează, apoi `Identification.FromRun` calculează $c(t)$ și $T_c$.
2. **Etapa 2**: scenariul complet cu $T_l = T_c$ și $T_{arr} = T_c + 60$ se rulează de la $t = 0$.

### De ce este exact, nu aproximativ

**Afirmație.** Programul de canale pe $[0, T_c]$ este același în ambele etape, deci etapa 2 reproduce același $T_c$.

*Demonstrație (schiță riguroasă).*

1. **Mulțimea cererilor.** Toate cererile de lovitură au $r \ge T_l + 0{,}3 > T_c$; deci pentru $t < T_c$ mulțimea cererilor active este aceeași.
2. **Fluxuri aleatoare izolate.** Fiecare dronă își extrage valorile din $\text{Mix}(s, d)$ în aceeași ordine; durata orizontului nu schimbă extragerile anterioare ([[02_Modelul_simularii]]).
3. **Starea luptei.** Kamikazele și momelile de asalt așteaptă pe sol până la $T_l$: nu zboară (deci nu pot fi lovite), nu atrag foc, nu consumă numere aleatoare. Armele inamice extrag numere doar când trag într-o dronă în zbor; înainte de $T_c$ țintele posibile sunt aceleași.
4. **Strategii deterministe.** Fiecare strategie este funcție pură de starea cererilor, cu egalități rezolvate după identificator.
5. **Concluzie.** Starea sistemului pe $[0, T_c)$ coincide, deci și evenimentele `Complete` ale încărcărilor de imagini; $T_c$ calculat din etapa 2 este egal cu cel din etapa 1. ∎

### Verificarea automată

La fiecare rulare, `CoreRunner` (secțiunea `check`) recalculează identificarea din jurnalul etapei 2 și compară:

```csharp
bool valid = Math.Abs(again.ConfirmedAt - mr.Identification.ConfirmedAt) < 1e-9;
```

Rularea din 2026-11-12, 20 de seminți, toate cele cinci strategii: **„Self-check OK: the recon phase is identical in both stages.”**

## 9.7 Metrica de succes

Misiunea reușește dacă cel puțin $\lfloor (k+1)/2 \rfloor$ kamikaze (4 din 8) îndeplinesc cumulativ:

$$
\text{Reușită}(d) \iff \forall\, r \in \text{Cereri}(d):\ r \text{ terminată la timp} \ \land\ d \text{ a lovit ținta}
$$

A doua condiție există doar cu stratul de luptă: o dronă doborâtă nu contează, chiar dacă transmisiile ei au fost la timp ([[10_Stratul_de_lupta]]). Că drona „a lovit ținta” nu înseamnă că ținta a fost distrusă; distrugerea are probabilitatea $P_{kill}$.
