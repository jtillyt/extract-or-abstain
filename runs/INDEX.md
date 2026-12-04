# Runs

Run folders keep the names the scoring code expects (R01–R45, B0-*, B1-*); dates come from each run's
`config.json` (training runs) or its first `*.summary.json` (evaluations). Folder contents came from the paper
evidence pack copied off rook (see `release/MANIFEST.md`). This folder is not in git.

| Run | Started | Finished | Test outputs | Settings |
|---|---|---|---|---|
| B0-logs |  |  |  |  |
| B0-qwen3.5-0.8b |  | 2026-11-07 23:09:22 |  | dev greedy |
| B0-qwen3.5-0.8b-nt512-s0 |  | 2026-11-12 11:33:00 | yes | dev 1 sample(s), temperature 0.7, top_p 0.8, top_k 20, presence_penalty 1.5, seed 0 |
| B0-qwen3.5-0.8b-nt512-s1 |  | 2026-11-12 11:34:18 | yes | dev 1 sample(s), temperature 0.7, top_p 0.8, top_k 20, presence_penalty 1.5, seed 1 |
| B0-qwen3.5-0.8b-nt512-s2 |  | 2026-11-12 11:35:35 | yes | dev 1 sample(s), temperature 0.7, top_p 0.8, top_k 20, presence_penalty 1.5, seed 2 |
| B0-qwen3.5-27b |  | 2026-11-12 11:29:18 |  | dev greedy |
| B0-qwen3.5-27b-nt512-s0 |  | 2026-11-12 11:55:13 | yes | dev 1 sample(s), temperature 0.7, top_p 0.8, top_k 20, presence_penalty 1.5, seed 0 |
| B0-qwen3.5-27b-nt512-s1 |  | 2026-11-12 11:59:36 | yes | dev 1 sample(s), temperature 0.7, top_p 0.8, top_k 20, presence_penalty 1.5, seed 1 |
| B0-qwen3.5-27b-nt512-s2 |  | 2026-11-12 12:03:52 | yes | dev 1 sample(s), temperature 0.7, top_p 0.8, top_k 20, presence_penalty 1.5, seed 2 |
| B0-qwen3.5-2b |  | 2026-11-07 23:10:42 |  | dev greedy |
| B0-qwen3.5-2b-nt512-s0 |  | 2026-11-12 11:37:04 | yes | dev 1 sample(s), temperature 0.7, top_p 0.8, top_k 20, presence_penalty 1.5, seed 0 |
| B0-qwen3.5-2b-nt512-s1 |  | 2026-11-12 11:38:24 | yes | dev 1 sample(s), temperature 0.7, top_p 0.8, top_k 20, presence_penalty 1.5, seed 1 |
| B0-qwen3.5-2b-nt512-s2 |  | 2026-11-12 11:39:45 | yes | dev 1 sample(s), temperature 0.7, top_p 0.8, top_k 20, presence_penalty 1.5, seed 2 |
| B0-qwen3.5-4b |  | 2026-11-07 22:33:30 | yes | dev greedy |
| B0-qwen3.5-4b-nt512-s0 |  | 2026-11-12 11:41:32 | yes | dev 1 sample(s), temperature 0.7, top_p 0.8, top_k 20, presence_penalty 1.5, seed 0 |
| B0-qwen3.5-4b-nt512-s1 |  | 2026-11-12 11:43:15 | yes | dev 1 sample(s), temperature 0.7, top_p 0.8, top_k 20, presence_penalty 1.5, seed 1 |
| B0-qwen3.5-4b-nt512-s2 |  | 2026-11-12 11:44:57 | yes | dev 1 sample(s), temperature 0.7, top_p 0.8, top_k 20, presence_penalty 1.5, seed 2 |
| B0-qwen3.5-9b |  | 2026-11-07 23:12:44 |  | dev greedy |
| B0-qwen3.5-9b-nt512-s0 |  | 2026-11-12 11:47:07 | yes | dev 1 sample(s), temperature 0.7, top_p 0.8, top_k 20, presence_penalty 1.5, seed 0 |
| B0-qwen3.5-9b-nt512-s1 |  | 2026-11-12 11:49:01 | yes | dev 1 sample(s), temperature 0.7, top_p 0.8, top_k 20, presence_penalty 1.5, seed 1 |
| B0-qwen3.5-9b-nt512-s2 |  | 2026-11-12 11:50:54 | yes | dev 1 sample(s), temperature 0.7, top_p 0.8, top_k 20, presence_penalty 1.5, seed 2 |
| B0-qwen3.6-27b-nt-t04-c128-s0 |  | 2026-11-12 11:55:35 |  | dev 1 sample(s), temperature 0.4, top_p 0.8, top_k 20, presence_penalty 1.5, seed 0 |
| B0-qwen3.6-27b-nt-t04-c128-s1 |  | 2026-11-12 11:59:22 |  | dev 1 sample(s), temperature 0.4, top_p 0.8, top_k 20, presence_penalty 1.5, seed 1 |
| B0-qwen3.6-27b-nt-t04-c128-s2 |  | 2026-11-12 12:03:07 |  | dev 1 sample(s), temperature 0.4, top_p 0.8, top_k 20, presence_penalty 1.5, seed 2 |
| B0-qwen3.6-27b-nt-t04-c512-s0 |  | 2026-11-12 12:07:10 |  | dev 1 sample(s), temperature 0.4, top_p 0.8, top_k 20, presence_penalty 1.5, seed 0 |
| B0-qwen3.6-27b-nt-t04-c512-s1 |  | 2026-11-12 12:11:13 |  | dev 1 sample(s), temperature 0.4, top_p 0.8, top_k 20, presence_penalty 1.5, seed 1 |
| B0-qwen3.6-27b-nt-t04-c512-s2 |  | 2026-11-12 12:15:15 |  | dev 1 sample(s), temperature 0.4, top_p 0.8, top_k 20, presence_penalty 1.5, seed 2 |
| B0-qwen3.6-27b-nt-t07-c128-s0 |  | 2026-11-12 12:19:01 |  | dev 1 sample(s), temperature 0.7, top_p 0.8, top_k 20, presence_penalty 1.5, seed 0 |
| B0-qwen3.6-27b-nt-t07-c128-s1 |  | 2026-11-12 12:22:48 |  | dev 1 sample(s), temperature 0.7, top_p 0.8, top_k 20, presence_penalty 1.5, seed 1 |
| B0-qwen3.6-27b-nt-t07-c128-s2 |  | 2026-11-12 12:26:35 |  | dev 1 sample(s), temperature 0.7, top_p 0.8, top_k 20, presence_penalty 1.5, seed 2 |
| B0-qwen3.6-27b-nt-t07-c512-s0 |  | 2026-11-12 12:30:38 |  | dev 1 sample(s), temperature 0.7, top_p 0.8, top_k 20, presence_penalty 1.5, seed 0 |
| B0-qwen3.6-27b-nt-t07-c512-s1 |  | 2026-11-12 12:34:44 |  | dev 1 sample(s), temperature 0.7, top_p 0.8, top_k 20, presence_penalty 1.5, seed 1 |
| B0-qwen3.6-27b-nt-t07-c512-s2 |  | 2026-11-12 12:38:47 |  | dev 1 sample(s), temperature 0.7, top_p 0.8, top_k 20, presence_penalty 1.5, seed 2 |
| B0-qwen3.6-27b-nt-t10-c128-s0 |  | 2026-11-12 12:42:36 |  | dev 1 sample(s), temperature 1, top_p 0.8, top_k 20, presence_penalty 1.5, seed 0 |
| B0-qwen3.6-27b-nt-t10-c128-s1 |  | 2026-11-12 12:46:24 |  | dev 1 sample(s), temperature 1, top_p 0.8, top_k 20, presence_penalty 1.5, seed 1 |
| B0-qwen3.6-27b-nt-t10-c128-s2 |  | 2026-11-12 12:50:12 |  | dev 1 sample(s), temperature 1, top_p 0.8, top_k 20, presence_penalty 1.5, seed 2 |
| B0-qwen3.6-27b-nt-t10-c512-s0 |  | 2026-11-12 12:54:18 |  | dev 1 sample(s), temperature 1, top_p 0.8, top_k 20, presence_penalty 1.5, seed 0 |
| B0-qwen3.6-27b-nt-t10-c512-s1 |  | 2026-11-12 12:58:24 |  | dev 1 sample(s), temperature 1, top_p 0.8, top_k 20, presence_penalty 1.5, seed 1 |
| B0-qwen3.6-27b-nt-t10-c512-s2 |  | 2026-11-12 13:02:30 |  | dev 1 sample(s), temperature 1, top_p 0.8, top_k 20, presence_penalty 1.5, seed 2 |
| B0-qwen3.6-27b-th-t06-c16k-s0 |  | 2026-11-12 12:11:33 |  | dev 1 sample(s), temperature 0.6, top_p 0.95, top_k 20, presence_penalty 0, seed 0 |
| B0-qwen3.6-27b-th-t06-c16k-s1 |  | 2026-11-12 12:31:42 |  | dev 1 sample(s), temperature 0.6, top_p 0.95, top_k 20, presence_penalty 0, seed 1 |
| B0-qwen3.6-27b-th-t06-c16k-s2 |  | 2026-11-12 12:51:18 |  | dev 1 sample(s), temperature 0.6, top_p 0.95, top_k 20, presence_penalty 0, seed 2 |
| B0-qwen3.6-27b-th-t06-c4k-s0 |  | 2026-11-12 12:11:33 |  | dev 1 sample(s), temperature 0.6, top_p 0.95, top_k 20, presence_penalty 0, seed 0 |
| B0-qwen3.6-27b-th-t06-c4k-s1 |  | 2026-11-12 12:31:42 |  | dev 1 sample(s), temperature 0.6, top_p 0.95, top_k 20, presence_penalty 0, seed 1 |
| B0-qwen3.6-27b-th-t06-c4k-s2 |  | 2026-11-12 12:51:18 |  | dev 1 sample(s), temperature 0.6, top_p 0.95, top_k 20, presence_penalty 0, seed 2 |
| B0-qwen3.6-27b-th-t10-c16k-s0 |  | 2026-11-12 12:24:38 | yes | dev 1 sample(s), temperature 1, top_p 0.95, top_k 20, presence_penalty 0, seed 0 |
| B0-qwen3.6-27b-th-t10-c16k-s1 |  | 2026-11-12 12:44:42 | yes | dev 1 sample(s), temperature 1, top_p 0.95, top_k 20, presence_penalty 0, seed 1 |
| B0-qwen3.6-27b-th-t10-c16k-s2 |  | 2026-11-12 13:04:41 | yes | dev 1 sample(s), temperature 1, top_p 0.95, top_k 20, presence_penalty 0, seed 2 |
| B0-qwen3.6-27b-th-t10-c4k-s0 |  | 2026-11-12 12:24:38 |  | dev 1 sample(s), temperature 1, top_p 0.95, top_k 20, presence_penalty 0, seed 0 |
| B0-qwen3.6-27b-th-t10-c4k-s1 |  | 2026-11-12 12:44:42 |  | dev 1 sample(s), temperature 1, top_p 0.95, top_k 20, presence_penalty 0, seed 1 |
| B0-qwen3.6-27b-th-t10-c4k-s2 |  | 2026-11-12 13:04:41 |  | dev 1 sample(s), temperature 1, top_p 0.95, top_k 20, presence_penalty 0, seed 2 |
| B0-qwen3.8-27b-fp8 |  | 2026-11-07 23:16:44 |  | dev greedy |
| B1-qwen3.5-4b |  | 2026-11-09 21:39:29 | yes | dev 8 samples, temperature 1, seed 0 |
| B1-qwen3.6-27b-th-t10-c16k |  | 2026-11-12 15:17:01 | yes | dev 8 sample(s), temperature 1, top_p 0.95, top_k 20, presence_penalty 0, seed 0 |
| checks |  | 2026-11-09 21:35:24 |  | dev 8 samples, temperature 1, seed 0 |
| dry-01 | 2026-11-08 00:09:22 | 2026-11-08 00:21:41 |  | lam=3.0, lr=1e-06, seed=0 |
| dry-sft | 2026-11-12 09:19:46 | 2026-11-12 09:21:03 |  | lr=1e-05, seed=0 |
| failed |  |  |  |  |
| logs |  |  |  |  |
| R01 | 2026-11-08 00:26:45 | 2026-11-08 04:24:28 | yes | lam=0.0, lr=1e-06, seed=0 |
| R02 | 2026-11-08 00:26:45 | 2026-11-08 04:31:48 | yes | lam=1.0, lr=1e-06, seed=0 |
| R03 | 2026-11-08 00:26:45 | 2026-11-08 04:31:33 | yes | lam=3.0, lr=1e-06, seed=0 |
| R04 | 2026-11-08 10:50:18 | 2026-11-08 14:46:54 | yes | lam=0.0, lr=1e-06, seed=1 |
| R05 | 2026-11-08 10:50:18 | 2026-11-08 14:53:50 | yes | lam=1.0, lr=1e-06, seed=1 |
| R06 | 2026-11-08 10:50:18 | 2026-11-08 14:53:36 | yes | lam=3.0, lr=1e-06, seed=1 |
| R07 | 2026-11-08 15:03:53 | 2026-11-08 19:04:39 | yes | lam=0.0, lr=1e-06, seed=2 |
| R08 | 2026-11-08 15:10:51 | 2026-11-08 19:18:54 | yes | lam=1.0, lr=1e-06, seed=2 |
| R09 | 2026-11-08 15:10:38 | 2026-11-08 19:18:33 | yes | lam=3.0, lr=1e-06, seed=2 |
| R10 | 2026-11-08 20:21:22 | 2026-11-09 00:18:59 | yes | lam=1.0, lr=1e-06, seed=0 |
| R11 | 2026-11-08 20:21:22 | 2026-11-09 00:26:24 | yes | lam=3.0, lr=1e-06, seed=0 |
| R12 | 2026-11-08 20:21:22 | 2026-11-09 00:24:51 | yes | lam=1.0, lr=1e-06, seed=1 |
| R13 | 2026-11-09 00:35:37 | 2026-11-09 04:31:57 | yes | lam=3.0, lr=1e-06, seed=1 |
| R14 | 2026-11-09 00:43:04 | 2026-11-09 04:51:04 | yes | lam=1.0, lr=1e-06, seed=2 |
| R15 | 2026-11-09 00:41:38 | 2026-11-09 04:49:23 | yes | lam=3.0, lr=1e-06, seed=2 |
| R16 | 2026-11-12 10:38:53 | 2026-11-12 10:57:23 |  | lr=3e-06, seed=0 |
| R17 | 2026-11-12 10:38:53 | 2026-11-12 10:57:41 | yes | lr=1e-05, seed=0 |
| R18 | 2026-11-12 10:38:53 | 2026-11-12 10:57:39 |  | lr=3e-05, seed=0 |
| R19 | 2026-11-12 11:16:14 | 2026-11-12 11:33:43 | yes | lr=1e-05, seed=1 |
| R20 | 2026-11-12 11:16:14 | 2026-11-12 11:34:23 | yes | lr=1e-05, seed=2 |
| R21 | 2026-11-12 18:50:31 | 2026-11-12 22:46:40 | yes | lam=1.0, lr=3e-06, seed=0 |
| R22 | 2026-11-12 18:50:31 | 2026-11-12 22:53:33 |  | lam=1.0, lr=1e-05, seed=0 |
| R23 | 2026-11-12 23:14:22 | 2026-11-13 03:09:54 | yes | lam=1.0, lr=3e-06, seed=1 |
| R24 | 2026-11-12 23:14:42 | 2026-11-13 03:21:17 | yes | lam=1.0, lr=3e-06, seed=2 |
| R25 | 2026-11-12 23:15:02 | 2026-11-13 03:17:44 | yes | lam=3.0, lr=3e-06, seed=0 |
| R26 | 2026-11-13 03:26:19 | 2026-11-13 07:21:16 | yes | lam=3.0, lr=3e-06, seed=1 |
| R27 | 2026-11-13 03:37:46 | 2026-11-13 07:44:03 | yes | lam=3.0, lr=3e-06, seed=2 |
| R28 | 2026-11-13 08:15:49 | 2026-11-13 12:13:15 | yes | lam=1.0, lr=1e-06, seed=0 |
| R29 | 2026-11-13 08:15:49 | 2026-11-13 12:20:27 | yes | lam=3.0, lr=1e-06, seed=0 |
| R30 | 2026-11-13 08:15:49 | 2026-11-13 12:18:21 | yes | lam=1.0, lr=1e-06, seed=1 |
| R31 | 2026-11-13 12:29:33 | 2026-11-13 16:25:38 | yes | lam=3.0, lr=1e-06, seed=1 |
| R32 | 2026-11-13 12:36:51 | 2026-11-13 16:44:28 | yes | lam=1.0, lr=1e-06, seed=2 |
| R33 | 2026-11-13 12:34:54 | 2026-11-13 16:41:20 | yes | lam=3.0, lr=1e-06, seed=2 |
| R34 | 2026-11-13 16:42:00 | 2026-11-13 20:38:25 | yes | lam=1.0, lr=3e-06, seed=0 |
| R35 | 2026-11-13 17:00:56 | 2026-11-13 21:03:17 | yes | lam=1.0, lr=3e-06, seed=1 |
| R36 | 2026-11-13 16:57:53 | 2026-11-13 21:03:18 | yes | lam=1.0, lr=3e-06, seed=2 |
| R37 | 2026-11-13 20:54:46 | 2026-11-14 00:51:38 | yes | lam=3.0, lr=3e-06, seed=0 |
| R38 | 2026-11-13 21:19:45 | 2026-11-14 01:22:27 | yes | lam=3.0, lr=3e-06, seed=1 |
| R39 | 2026-11-13 21:19:48 | 2026-11-14 01:25:47 | yes | lam=3.0, lr=3e-06, seed=2 |
| R40 | 2026-11-14 01:08:00 | 2026-11-14 05:04:53 | yes | lam=1.0, lr=3e-06, seed=0 |
| R41 | 2026-11-14 01:38:59 | 2026-11-14 05:41:51 | yes | lam=1.0, lr=3e-06, seed=1 |
| R42 | 2026-11-14 01:42:23 | 2026-11-14 05:48:19 | yes | lam=1.0, lr=3e-06, seed=2 |
| R43 | 2026-11-14 05:21:14 | 2026-11-14 09:17:58 | yes | lam=3.0, lr=3e-06, seed=0 |
| R44 | 2026-11-14 05:58:18 | 2026-11-14 10:00:57 | yes | lam=3.0, lr=3e-06, seed=1 |
| R45 | 2026-11-14 06:04:50 | 2026-11-14 10:10:41 | yes | lam=3.0, lr=3e-06, seed=2 |
| smoke |  |  |  |  |
| stageF-analysis |  |  |  |  |
| stageF-logs |  |  |  |  |
