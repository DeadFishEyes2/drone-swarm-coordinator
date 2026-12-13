---
tags: [capitol, bruiaj]
---

# 6. Război electronic și bruiaj

← [[05_Legatura_radio_si_canalele_de_comunicatie]] · Următorul: [[07_Computer_vision_si_recunoastere]]

## 6.1 Modelul amenințării

Legăturile dintre stația de control și roi pot fi atacate cu bruiaj direcțional sau de bandă largă. În simulare, războiul electronic este modelat ca **degradare a capacității** limitată în timp: pe durata unei ferestre, un număr de canale devine inutilizabil.

```
Funcționare normală:      [ Canal 0 ] [ Canal 1 ] [ Canal 2 ] [ Canal 3 ]   (M = 4)
Fereastră de bruiaj:      [ Canal 0 ] [ Canal 1 ] [ Canal 2 ] [ BRUIAT  ]   (M_disp = 3)
După încetarea bruiajului:[ Canal 0 ] [ Canal 1 ] [ Canal 2 ] [ Canal 3 ]   (M_disp = 4)
```

## 6.2 Fereastra de bruiaj

O fereastră este definită de trei numere: momentul de început $t_s$, momentul de sfârșit $t_e$ și numărul de canale pierdute $L$. Implicit, scenariul **nu** are bruiaj ($L = 0$). Scenariul contestat folosește $t_s = 85$ s, $t_e = 115$ s, $L \in \{1, 2\}$, care se suprapune cu faza finală a loviturii.

$$
M_{disp}(t) = \max\left(0,\ M - \sum_{j \,:\, t \in [t_{s,j},\, t_{e,j})} L_j\right)
$$

Ferestrele se adună: două ferestre simultane elimină $L_1 + L_2$ canale.

## 6.3 Secvența de preemțiune

La fiecare pas, înainte de alocare:

1. Se calculează $M_{disp}(t)$.
2. Orice cerere care rulează pe un canal cu indice $c \ge M_{disp}(t)$ este scoasă din canal: devine `Pending`, canalul se eliberează, se înregistrează un eveniment `Preempt`.
3. Cererea păstrează `Remaining`, dar la repornire plătește din nou $H = 0{,}2$ s.
4. Celelalte cereri concurează pentru canalele rămase.
5. Când bruiajul încetează, $M_{disp}$ revine la $M$ și strategia repopulează canalele.

Dacă cererea întreruptă avea termen *Hard* sau *Firm*, timpul pierdut crește probabilitatea ratării și a abandonului dronei ([[04_Algoritmi_de_ghidare_si_control]]).

## 6.4 Efectul asupra aprovizionării cu canale

Fereastra critică a loviturii este $[T_{arr} - 28,\ T_{arr} - 6]$ ([[11_Analiza_schedulabilitatii]]). Pentru $T_{arr} \approx 106$ s ea acoperă aproximativ $[78, 100]$ s, deci se suprapune cu bruiajul pe $[85, 100]$, adică $15$ s din $22$. Capacitatea în fereastră devine

$$
S = M \cdot 22 - L \cdot 15 = 88 - 15 L \quad \Rightarrow \quad S = 73 \ (L = 1), \quad S = 58 \ (L = 2)
$$

față de cererea de lovitură, de ordinul a $35$–$47$ canal-secunde ([[11_Analiza_schedulabilitatii]]). Lovitura singură încape, dar nu și împreună cu traficul de fond.

## 6.5 Rezultate

Rulări de 20 de seminți, $M = 4$, fereastră $[85, 115]$ s, recalculate pe 2026-11-12. Procentul este fracția misiunilor reușite.

### Cu stratul de luptă (scenariul complet)

| Strategie | 1 canal pierdut | 2 canale pierdute |
|---|---|---|
| RoundRobin | 5 % | 5 % |
| FixedPrio | 95 % | 95 % |
| EDF | 95 % | 85 % |
| DynamicPrio | 95 % | 80 % |
| MissionValue | 95 % | 95 % |

### Doar planificare (fără luptă; `Battle = false`)

| Strategie | 1 canal pierdut | 2 canale pierdute |
|---|---|---|
| RoundRobin | 0 % | 0 % |
| FixedPrio | 100 % | 100 % |
| EDF | 95 % | 0 % |
| DynamicPrio | 95 % | 45 % |
| MissionValue | 65 % | 20 % |

### Interpretare

- **Round-Robin** nu rezistă: tăierea în cuante cu handover consumă capacitatea tocmai când este scăzută.
- **FixedPrio** este cea mai robustă la bruiaj, deoarece kamikazele au rangul 1 și preiau canalele; telemetria absoarbe pierderea. Prețul: multe ratări la cererile de rang inferior (coloana „Missed” din [[12_Experimente_si_rezultate]]) și așteptări lungi pentru ele.
- **EDF și DynamicPrio** cedează la două canale pierdute fără luptă; mecanismul (cereri *Soft* întârziate care păstrează un termen deja trecut) este în [[11_Analiza_schedulabilitatii]].
- **MissionValue** are un comportament dependent de scenariu: bun cu stratul de luptă, slab în scenariul de planificare pură, unde ponderile nu mai reflectă valoarea reală a țintelor (fără luptă, toate au ponderea $100$).

> [!warning] Diferență față de documentația veche
> `docs/scenarios/jamming_and_interference.md` raporta pentru bruiaj „Dynamic Priority ≈ 95 %, EDF ≈ 60 %, Round-Robin ≈ 35 %”. Aceste numere nu au fost reproduse: pe codul actual, cu 20 de seminți, rezultatele sunt cele de mai sus, iar EDF și DynamicPrio sunt apropiate între ele.

## 6.6 Limitări

- Bruiajul este global (afectează numărul de canale), nu geografic; nu depinde de poziția dronelor față de jammer.
- Nu există bruiaj de poziție (GPS) sau înșelare (spoofing).
- Nu se modelează o strategie adaptivă (salt de frecvență, schimbarea canalelor bruiate); canalele bruiate sunt întotdeauna cele cu indice cel mai mare.
