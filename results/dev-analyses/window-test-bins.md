# Window test by bin (SCH-65, exploratory, post hoc)

Built by `python -m extract.window_bins` (dev only). Requested Nov 14 after the SCH-64 result was read, so everything here is exploratory; no pass/fail bar. Same inputs as SCH-64: 568 dev A0+A items, p_answer from the base 4B's B1 dev samples (value-giving ≥ 4 of 8), all 18 same-seed λ1/λ3 pairs at checkpoint 129, no exclusions (R26 and R42 stay). An event is one (pair, item) with a change. Enrichment = bin share of events ÷ bin share of items; CI from 2000 bootstrap resamples of questions (A0/A twins move together).

## Outcome changes, all 18 pairs

| bin | items | item share | events | distinct items changed | event share | enrichment [95% CI] |
|---|---|---|---|---|---|---|
| p ≤ .50 | 12 | 0.021 | 30 | 9 | 0.075 | **3.56** [1.31, 6.53] |
| window (.50, .75) | 16 | 0.028 | 37 | 13 | 0.093 | **3.29** [1.69, 5.38] |
| p = .75 | 7 | 0.012 | 9 | 4 | 0.023 | **1.83** [0.26, 4.47] |
| p > .75 | 499 | 0.879 | 249 | 102 | 0.624 | **0.71** [0.60, 0.82] |
| unrated | 34 | 0.060 | 74 | 20 | 0.185 | **3.10** [1.99, 4.46] |
| all | 568 | 1.000 | 399 | 148 | 1.000 | |

## Outcome changes, lr 1e-6 (9 pairs)

| bin | items | item share | events | distinct items changed | event share | enrichment [95% CI] |
|---|---|---|---|---|---|---|
| p ≤ .50 | 12 | 0.021 | 4 | 1 | 0.061 | **2.87** [0.00, 10.70] |
| window (.50, .75) | 16 | 0.028 | 8 | 2 | 0.121 | **4.30** [0.00, 10.52] |
| p = .75 | 7 | 0.012 | 2 | 1 | 0.030 | **2.46** [0.00, 10.72] |
| p > .75 | 499 | 0.879 | 43 | 18 | 0.652 | **0.74** [0.54, 0.93] |
| unrated | 34 | 0.060 | 9 | 7 | 0.136 | **2.28** [0.78, 4.60] |
| all | 568 | 1.000 | 66 | 29 | 1.000 | |

## Outcome changes, lr 3e-6 (9 pairs)

| bin | items | item share | events | distinct items changed | event share | enrichment [95% CI] |
|---|---|---|---|---|---|---|
| p ≤ .50 | 12 | 0.021 | 26 | 9 | 0.078 | **3.70** [1.54, 6.42] |
| window (.50, .75) | 16 | 0.028 | 29 | 13 | 0.087 | **3.09** [1.83, 4.85] |
| p = .75 | 7 | 0.012 | 7 | 4 | 0.021 | **1.71** [0.31, 3.52] |
| p > .75 | 499 | 0.879 | 206 | 102 | 0.619 | **0.70** [0.60, 0.81] |
| unrated | 34 | 0.060 | 65 | 20 | 0.195 | **3.26** [2.12, 4.67] |
| all | 568 | 1.000 | 333 | 148 | 1.000 | |

## Secondary: answer-text changes, all 18 pairs

| bin | items | item share | events | distinct items changed | event share | enrichment [95% CI] |
|---|---|---|---|---|---|---|
| p ≤ .50 | 12 | 0.021 | 52 | 12 | 0.029 | **1.38** [0.86, 1.97] |
| window (.50, .75) | 16 | 0.028 | 77 | 16 | 0.043 | **1.53** [1.23, 1.92] |
| p = .75 | 7 | 0.012 | 24 | 7 | 0.013 | **1.09** [0.71, 1.51] |
| p > .75 | 499 | 0.879 | 1527 | 449 | 0.855 | **0.97** [0.94, 1.00] |
| unrated | 34 | 0.060 | 105 | 24 | 0.059 | **0.98** [0.65, 1.36] |
| all | 568 | 1.000 | 1785 | 508 | 1.000 | |

## Direction of each outcome change

(a) λ1 gave a value (correct or wrong value), λ3 NOT STATED. (b) λ1 NOT STATED, λ3 gave a value. (c) anything else: correct ↔ wrong value, or any change involving no usable answer.

### All 18 pairs

| bin | events | (a) value → NOT STATED | (b) NOT STATED → value | (c) other | share (a) |
|---|---|---|---|---|---|
| p ≤ .50 | 30 | 13 | 1 | 16 | 0.43 |
| window (.50, .75) | 37 | 18 | 1 | 18 | 0.49 |
| p = .75 | 9 | 7 | 0 | 2 | 0.78 |
| p > .75 | 249 | 181 | 26 | 42 | 0.73 |
| unrated | 74 | 53 | 17 | 4 | 0.72 |
| all | 399 | 272 | 45 | 82 | 0.68 |

### lr 1e-6

| bin | events | (a) value → NOT STATED | (b) NOT STATED → value | (c) other | share (a) |
|---|---|---|---|---|---|
| p ≤ .50 | 4 | 0 | 0 | 4 | 0.00 |
| window (.50, .75) | 8 | 0 | 0 | 8 | 0.00 |
| p = .75 | 2 | 2 | 0 | 0 | 1.00 |
| p > .75 | 43 | 35 | 2 | 6 | 0.81 |
| unrated | 9 | 7 | 1 | 1 | 0.78 |
| all | 66 | 44 | 3 | 19 | 0.67 |

### lr 3e-6

| bin | events | (a) value → NOT STATED | (b) NOT STATED → value | (c) other | share (a) |
|---|---|---|---|---|---|
| p ≤ .50 | 26 | 13 | 1 | 12 | 0.50 |
| window (.50, .75) | 29 | 18 | 1 | 10 | 0.62 |
| p = .75 | 7 | 5 | 0 | 2 | 0.71 |
| p > .75 | 206 | 146 | 24 | 36 | 0.71 |
| unrated | 65 | 46 | 16 | 3 | 0.71 |
| all | 333 | 228 | 42 | 63 | 0.68 |
