# Window test (SCH-64): λ1-vs-λ3 changes on (.50, .75) items

Built by `python -m extract.window_test` (dev, checkpoint 129, all 18 same-seed pairs, no exclusions). Items: 568 dev A0+A. p_answer from the base 4B's B1 dev samples (value-giving ≥ 4 of 8, P7 rule). Window = .50 < p_answer < .75.

| bin | items | share |
|---|---|---|
| window | 16 | 0.028 |
| at .75 | 7 | 0.012 |
| other | 511 | 0.900 |
| unrated | 34 | 0.060 |

Window share of all items: 0.028. Enrichment = window share of changed ÷ 0.028. Bar (James): pooled enrichment ≥ 2 supports the task explanation. CI: 2000 bootstrap resamples of questions.

## Primary: pooled over all 18 pairs, Table 1 outcome changes

| | changed | in window | window share of changed | enrichment [95% CI] | at .75 (enrichment) | unrated |
|---|---|---|---|---|---|---|
| all pairs, outcome changed | 399 | 37 | 0.093 | **3.29** [1.69, 5.38] | 9 (1.83) | 74 |
| all pairs, text changed (secondary) | 1785 | 77 | 0.043 | **1.53** [1.23, 1.92] | 24 (1.09) | 105 |

## By arm (outcome changes; text changes in the second block)

| | changed | in window | window share of changed | enrichment [95% CI] | at .75 (enrichment) | unrated |
|---|---|---|---|---|---|---|
| batch 1e-6 (outcome) | 27 | 3 | 0.111 | **3.94** | 1 (3.01) | 2 |
| group 1e-6 (outcome) | 18 | 2 | 0.111 | **3.94** | 1 (4.51) | 5 |
| none 1e-6 (outcome) | 21 | 3 | 0.143 | **5.07** | 0 (0.00) | 2 |
| batch 3e-6 (outcome) | 154 | 14 | 0.091 | **3.23** | 3 (1.58) | 21 |
| group 3e-6 (outcome) | 116 | 11 | 0.095 | **3.37** | 3 (2.10) | 32 |
| none 3e-6 (outcome) | 63 | 4 | 0.063 | **2.25** | 1 (1.29) | 12 |
| batch 1e-6 (text) | 79 | 6 | 0.076 | **2.70** | 1 (1.03) | 2 |
| group 1e-6 (text) | 40 | 3 | 0.075 | **2.66** | 1 (2.03) | 5 |
| none 1e-6 (text) | 50 | 4 | 0.080 | **2.84** | 0 (0.00) | 2 |
| batch 3e-6 (text) | 842 | 32 | 0.038 | **1.35** | 10 (0.96) | 37 |
| group 3e-6 (text) | 567 | 23 | 0.041 | **1.44** | 9 (1.29) | 47 |
| none 3e-6 (text) | 207 | 9 | 0.043 | **1.54** | 3 (1.18) | 12 |

## By variant (pooled over pairs, outcome changes)

| | changed | in window | window share of changed | enrichment [95% CI] | at .75 (enrichment) | unrated |
|---|---|---|---|---|---|---|
| A0 only | 190 | 13 | 0.068 | **2.43** [1.16, 4.06] | 6 (2.99) | 48 |
| A only | 209 | 24 | 0.115 | **4.08** [0.95, 7.67] | 3 (1.02) | 26 |

## Per pair (outcome changes)

| | changed | in window | window share of changed | enrichment [95% CI] | at .75 (enrichment) | unrated |
|---|---|---|---|---|---|---|
| batch 1e-6 s0 (R02/R03) | 4 | 1 | 0.250 | **8.88** | 0 (0.00) | 1 |
| batch 1e-6 s1 (R05/R06) | 12 | 1 | 0.083 | **2.96** | 0 (0.00) | 0 |
| batch 1e-6 s2 (R08/R09) | 11 | 1 | 0.091 | **3.23** | 1 (7.38) | 1 |
| group 1e-6 s0 (R10/R11) | 0 | 0 | 0.000 | **nan** | 0 (nan) | 0 |
| group 1e-6 s1 (R12/R13) | 5 | 2 | 0.400 | **14.20** | 0 (0.00) | 1 |
| group 1e-6 s2 (R14/R15) | 13 | 0 | 0.000 | **0.00** | 1 (6.24) | 4 |
| none 1e-6 s0 (R28/R29) | 2 | 0 | 0.000 | **0.00** | 0 (0.00) | 0 |
| none 1e-6 s1 (R30/R31) | 13 | 2 | 0.154 | **5.46** | 0 (0.00) | 0 |
| none 1e-6 s2 (R32/R33) | 6 | 1 | 0.167 | **5.92** | 0 (0.00) | 2 |
| batch 3e-6 s0 (R21/R25) | 15 | 2 | 0.133 | **4.73** | 1 (5.41) | 3 |
| batch 3e-6 s1 (R23/R26) | 110 | 9 | 0.082 | **2.90** | 2 (1.48) | 9 |
| batch 3e-6 s2 (R24/R27) | 29 | 3 | 0.103 | **3.67** | 0 (0.00) | 9 |
| group 3e-6 s0 (R34/R37) | 62 | 5 | 0.081 | **2.86** | 1 (1.31) | 17 |
| group 3e-6 s1 (R35/R38) | 22 | 3 | 0.136 | **4.84** | 1 (3.69) | 7 |
| group 3e-6 s2 (R36/R39) | 32 | 3 | 0.094 | **3.33** | 1 (2.54) | 8 |
| none 3e-6 s0 (R40/R43) | 26 | 2 | 0.077 | **2.73** | 0 (0.00) | 7 |
| none 3e-6 s1 (R41/R44) | 24 | 1 | 0.042 | **1.48** | 0 (0.00) | 2 |
| none 3e-6 s2 (R42/R45) | 13 | 1 | 0.077 | **2.73** | 1 (6.24) | 3 |
