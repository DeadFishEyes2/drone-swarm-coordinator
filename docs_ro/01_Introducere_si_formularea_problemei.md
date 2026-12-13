---
tags: [capitol, introducere]
---

# 1. Introducere și formularea problemei

← [[00_Cuprins]] · Următorul: [[02_Modelul_simularii]]

## 1.1 Contextul

Un roi de drone autonome nu poate trimite nelimitat date către stația de control: legătura radio este o resursă **partajată și limitată**. În lucrare, resursa este un set de $M$ canale radio identice, pe care $N > M$ drone trebuie să-și facă loc. Fiecare comunicare are un termen limită, iar unele termene sunt vitale: dacă o dronă kamikaze nu primește la timp ultima corecție a țintei, rata și pierde ținta.

Astfel, problema alocării canalelor devine o problemă clasică de **planificare în timp real pe mai multe procesoare**: canalele sunt „procesoarele”, iar cererile de transmisie sunt „joburile” cu termene.

| Concept din timp real | Realizare în proiect |
|---|---|
| Procesoare ($M$) | Canale radio ($M \in [2, 8]$, implicit $M = 4$) |
| Sarcini | Drone ($N > M$) care cer acces la legătură |
| Job | Cerere de canal (`ChannelRequest`): moment de lansare $r_i$, durată $C_i$, termen $D_i$ |
| Cost de comutare de context | Timpul de handover $H = 0{,}2$ s, pierdut la fiecare (re)pornire pe un canal |
| Indisponibilitate a procesorului | Ferestre de bruiaj care elimină canale |
| Secțiune critică | Un singur emițător pe canal, la un moment dat |

## 1.2 Scenariul studiat

Scenariul principal este **Time-on-Target (ToT)** condiționat de recunoaștere:

1. Șase drone de recunoaștere (*Recon*) orbitează deasupra poziției inamice și încarcă periodic seturi de imagini prin canale.
2. Un detector de computer vision analizează imaginile. Încrederea se acumulează bayesian; ținta este **confirmată** când încrederea fuzionată atinge $0{,}95$ (momentul $T_c$).
3. Abia atunci cele $k = 8$ drone **kamikaze** primesc ținta, pornesc din locuri diferite și lovesc **simultan** la $T_{arr} = T_c + 60$ s.
4. Pe tot parcursul, relee, drone de logistică și momeli generează trafic și sprijin, iar inamicul trage în drone.

Componența implicită este $N = 25$ de drone:

| Tip | Număr | Rol |
|---|---|---|
| Kamikaze | 8 | Lovitură terminală |
| Recon | 6 | Imagini pentru identificare |
| Releu | 3 | Extind acoperirea radio |
| Logistică | 4 | Aprovizionarea avanpostului prietenos |
| Momeli | 4 | Atrag focul inamic |

Fără stratul de luptă (scenariul „vechi”, doar planificare) există $8 + 6 + 10 = 24$ de drone, dintre care 10 de fundal (relee și logistică) care trimit doar telemetrie.

## 1.3 Obiectivele lucrării

1. Să modeleze **fizica și cinematica** fiecărui tip de dronă suficient de fidel încât poziția să conteze corect pentru radio, vizibilitate și imagini ([[03_Modelarea_fizica_si_cinematica_dronelor]]).
2. Să descrie **lanțul de recunoaștere**: de la geometria camerei la confirmarea țintei ([[07_Computer_vision_si_recunoastere]]).
3. Să definească **cinci strategii de alocare a canalelor** și să le compare ([[08_Planificarea_resursei_radio]], [[12_Experimente_si_rezultate]]).
4. Să explice matematic **de ce** unele strategii cedează sub supraîncărcare ([[11_Analiza_schedulabilitatii]]).
5. Să asigure **reproductibilitatea**: aceeași sămânță dă aceleași rezultate ([[02_Modelul_simularii]], [[09_Lovirea_simultana_ToT]]).

## 1.4 Ipoteze și simplificări

- **Model cinematic.** Traiectoriile sunt prestabilite; nu se integrează forțe sau baterie ([[03_Modelarea_fizica_si_cinematica_dronelor]]).
- **Legătură binară.** O dronă are acoperire radio sau nu, în funcție de distanță și linia de vedere; nu se calculează un buget de legătură continuu ([[05_Legatura_radio_si_canalele_de_comunicatie]]).
- **Canale identice și semi-duplex**, cu un singur emițător pe canal.
- **Timp discret** cu pasul $\Delta t = 0{,}05$ s.
- **Detectorul** folosit în rulările în lot este un model statistic calibrat pe detectorul real (YOLO), nu rețeaua neuronală propriu-zisă ([[07_Computer_vision_si_recunoastere]]).
- **Inamic stocastic**, dar cu fluxuri aleatoare izolate pe entitate, ca recunoașterea să decurgă identic cu și fără lovitură ([[10_Stratul_de_lupta]]).

## 1.5 Contribuții

- Formularea problemei ca planificare pe $M$ procesoare cu clase de termene *Hard / Firm / Soft*.
- O execuție **în două etape**, exactă (nu aproximativă), care rezolvă dependența circulară dintre momentul confirmării $T_c$ și momentul loviturii ([[09_Lovirea_simultana_ToT]]).
- Un strat de luptă în același nucleu independent de motorul grafic.
- O comparație **reproductibilă** a cinci strategii pe o matrice de scenarii.

## 1.6 Structura lucrării

Capitolele 2–6 construiesc modelul (simulare, fizică, ghidare, radio, bruiaj). Capitolul 7 tratează recunoașterea. Capitolele 8–9 definesc strategiile și lovitura simultană. Capitolul 10 adaugă lupta. Capitolele 11–12 analizează teoretic și experimental. Capitolul 13 concluzionează.

```mermaid
flowchart LR
    F["3 Fizica<br/>zborului"] --> G["4 Ghidare"]
    G --> R["5 Radio"]
    B["6 Bruiaj"] --> R
    V["7 Computer<br/>vision"] --> T["9 Lovirea<br/>simultană"]
    R --> P["8 Planificarea<br/>canalelor"]
    P --> T
    L["10 Lupta"] --> T
    P --> A["11 Schedulabilitate"]
    T --> E["12 Experimente"]
    A --> E
```
