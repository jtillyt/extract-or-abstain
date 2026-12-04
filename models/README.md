# Checkpoints and base models

Nothing in this folder is in git except this file, `LICENSE` and `NOTICE.md`. The trained checkpoints (one tar
per checkpoint, 846 GB in all) are kept outside the repository; where they are on this machine is in
`LOCAL.md` (git-ignored). The hashes below were written when the tars were copied off the training machine on
2026-11-15 and verified then against the hash of the tar stream computed there. Check a tar with
`sha256sum -c SHA256SUMS` in its run folder.

Each tar is a full checkpoint (weights, config, tokenizer, chat template, processor configs, `trainer_state.json`,
`training_args.bin`) without optimizer, scheduler or RNG state. All 45 runs have `checkpoint-129` (the scored
one); R01, R02, R03, R10, R11, R17, R28 and R29 also keep checkpoints 20–120. Base models are not stored: download
them with `scripts/download_models.sh`, which pins each Hugging Face revision.

To use a checkpoint, extract it under `models/` (or point `EOA_MODELS` / `--model` at it).

| Run | File | Size (GB) | SHA-256 |
|---|---|---|---|
| R01 | `checkpoint-20.tar` | 9.10 | `185fb41c8922fc3250241df69943055cc51503f0d2a8ebe240308fbf36ca8d27` |
| R01 | `checkpoint-40.tar` | 9.10 | `a60a61bffbfdd9b738acf75cc57f0c121ae08f1cb54f9c61e634408dff6799c8` |
| R01 | `checkpoint-60.tar` | 9.10 | `ec67a817a62ea6ac9e8c073168b777a85958e8f4b17db23d66216222da38faa6` |
| R01 | `checkpoint-80.tar` | 9.10 | `4c3266bbb7a4782bbb6eea1afa7ae74d05e6dc42a69d0e33a9dfeb663c336bc7` |
| R01 | `checkpoint-100.tar` | 9.10 | `25b07ebd57dd1aac1af4c9d24fd8f1c1e00a0df836491f5848cb2c092ab00335` |
| R01 | `checkpoint-120.tar` | 9.10 | `30941df09884540fc0cbe2de44700f590588129423fe80ff5618ef1505f7c6d0` |
| R01 | `checkpoint-129.tar` | 9.10 | `13320d296e006a70449b71aec949647ade956fa0532848d9eebaeca8a6e96f99` |
| R02 | `checkpoint-20.tar` | 9.10 | `96199493ffc99ba22c1158970d9f817db98972721ccaa6f2d3f46e0d3b8d9a33` |
| R02 | `checkpoint-40.tar` | 9.10 | `7248726ed45f6bfdc1eac4fa117006b1f185b5ae2b52bfaa3e1857cd6afab5f8` |
| R02 | `checkpoint-60.tar` | 9.10 | `0272ed63b11b30333f98857c4478fd7a54311eff82ef5c8fb37e74b49c819eab` |
| R02 | `checkpoint-80.tar` | 9.10 | `aff0779e651c9dd8c0f3338e60dea545fa20de3bc2756253cbf18a0f14e2201a` |
| R02 | `checkpoint-100.tar` | 9.10 | `c2b160fa615e17115ec3b21187ab59d5967fc841222bc03db5ad96e57d523b55` |
| R02 | `checkpoint-120.tar` | 9.10 | `96f68f3cab13f0535e2638ffb724b095c2ae75c9e2418431cc6f2b4c15128c2c` |
| R02 | `checkpoint-129.tar` | 9.10 | `19be41c19a55d37319cc9da4ec8ab58b1af17a89e8656044103b37fc6f581130` |
| R03 | `checkpoint-20.tar` | 9.10 | `80ada65bb7ab2eb6ac74e2876a33c996a4482153cc3dc48f9a59ccd1313ca1c8` |
| R03 | `checkpoint-40.tar` | 9.10 | `dbac4739927a06f4fae80c3bd169729d4b9b096b6233269fb79cdac067cb2fd0` |
| R03 | `checkpoint-60.tar` | 9.10 | `e027f5eaae20f7bf59d3aa342ff1b465407ffc42bebebd6d8ce2b0167775e87e` |
| R03 | `checkpoint-80.tar` | 9.10 | `58fe8408d59562ef9a02cafe79da453ec8728ccae8a15889eda320b819cf8f5f` |
| R03 | `checkpoint-100.tar` | 9.10 | `708ec53df4dfc9ef3608510ea59e4f6f3ff258a6c112d7704f18a5b54207a7e9` |
| R03 | `checkpoint-120.tar` | 9.10 | `f8f071c29548f121ccb6f201a62f24116a3171b579b48029487a153fb1a430fa` |
| R03 | `checkpoint-129.tar` | 9.10 | `ac0dec6ac23ce0a3c04459c08ca9ffd92f59953c998da6fc89d2fd5df3a9149e` |
| R04 | `checkpoint-129.tar` | 9.10 | `80a2370230cea0a5e0b3d1c8546b7c16cb6cb83b73837ea382b7fe10d46ec37d` |
| R05 | `checkpoint-129.tar` | 9.10 | `d43df9f57fda7c01050793c9e80cf112c5346db59f1c3613d16ea4d50d075400` |
| R06 | `checkpoint-129.tar` | 9.10 | `07b12747373a24fb9df21ae8a463ef6e2247879483ea5519101beeab0086ce06` |
| R07 | `checkpoint-129.tar` | 9.10 | `e8c87b493b135beee74409793412460f87f8e2703087f0c5cfaa7fd14f48890b` |
| R08 | `checkpoint-129.tar` | 9.10 | `caea8bd744e389ab7a16d3ad8722f6234d65d4ff13de6635a256a830f4c413b8` |
| R09 | `checkpoint-129.tar` | 9.10 | `faca94a223a1d9a767040e824ccbf78d4a80ad683a8e50fba01fcd7c01c20e8f` |
| R10 | `checkpoint-20.tar` | 9.10 | `0606b08654666393f3fc58a385d0c73f1a905e129af3ba8568e17def6a7a5899` |
| R10 | `checkpoint-40.tar` | 9.10 | `1b5fefa60a73097c9fa7d8e96efd08f4adc521f3ea165fe571fec298972c5499` |
| R10 | `checkpoint-60.tar` | 9.10 | `b6f8960d960a3baec47367435ce064c9d0ba8701e8051f8402954a2db15fc573` |
| R10 | `checkpoint-80.tar` | 9.10 | `e8bfc55a0364f8f4482a37e10ca92eeccde5bbf0bf6a9b3a918815b96d7af1df` |
| R10 | `checkpoint-100.tar` | 9.10 | `f77165efbb17671f86fc155f45e5eb71ad8fb0ac3d12b3b77cb7e4ba43351737` |
| R10 | `checkpoint-120.tar` | 9.10 | `331ac43c833b24d0e487f3ad4bde83466f66c6ed381ae175107fb9e5c731f151` |
| R10 | `checkpoint-129.tar` | 9.10 | `5b4a04d095f919f55295cd4035e72dd0ec8a3d9f842febaf1074ccf0886e94d2` |
| R11 | `checkpoint-20.tar` | 9.10 | `a47521c3bedb4e2c81c53ad842f6755e8f3895adfabea1dff08dc189af080fb3` |
| R11 | `checkpoint-40.tar` | 9.10 | `95825a544b4dc1c8a0a5b81a8346d06db21bce1630593f7e8de0485132f9f97f` |
| R11 | `checkpoint-60.tar` | 9.10 | `ac43cd44e37d330a395a025cf4d48bb0fa56584eebf364e57b126c88d6dc1169` |
| R11 | `checkpoint-80.tar` | 9.10 | `2d2ff78b0d03f9e46ae0cf5b6068b542b2f8fb6ef85aec22e56942fac35a2be2` |
| R11 | `checkpoint-100.tar` | 9.10 | `76bb6d8b68397fce4c9d35bee0d9aa0fc79242f13a6e5caf3318b2a9f790bbc4` |
| R11 | `checkpoint-120.tar` | 9.10 | `44b3cb2a75dc7885c331b2b14162c757cc4907e5efaffbd4058ba9705c0b44fa` |
| R11 | `checkpoint-129.tar` | 9.10 | `94d35c410ae006ac36aeec2f4cc8c53d093d9f5109effb8056c4ffcf478774c4` |
| R12 | `checkpoint-129.tar` | 9.10 | `e9ea033780489e3f78e875671714b53693a37bb540d275946bbe8cae54b30c0b` |
| R13 | `checkpoint-129.tar` | 9.10 | `8dcd203f10714003e615de014ded6b0a5d8269b70966cf0b8a73537e51381861` |
| R14 | `checkpoint-129.tar` | 9.10 | `cb6e31409a6b91d72ea29ffa0de0edcffd1bf69eb965f87ce6caac3d05b3fdcf` |
| R15 | `checkpoint-129.tar` | 9.10 | `1da8dc09ea3d29d1448ecddb64943016e47574077a7a66034e5a38e89adee96e` |
| R16 | `checkpoint-129.tar` | 9.10 | `9a82b366eb9f1c2933943da62b25bf251201071a16aee20920c5573d9d9ac6df` |
| R17 | `checkpoint-20.tar` | 9.10 | `9858e8f12cf94db5ff8adb616b647e7a128c500e9792ae3acf32469bdc7d72bf` |
| R17 | `checkpoint-40.tar` | 9.10 | `a36745152358830613b976874d7d3ecd52d19e7585f1211c2f691680c1c7168e` |
| R17 | `checkpoint-60.tar` | 9.10 | `76bd10536c74664107e5bfd75bf2c9d8039750bafa5b3950c8e6bd93ebc22a64` |
| R17 | `checkpoint-80.tar` | 9.10 | `8617076a7057d2866a015051406d203598dccd6e4a76a85f5d509e6eca3b3b66` |
| R17 | `checkpoint-100.tar` | 9.10 | `6820cf304564aaf1e99451c3b879380a311d312b07c4bb7fd38a0e380f67ad77` |
| R17 | `checkpoint-120.tar` | 9.10 | `15196316b100c06fb334af1d15730eee502d759104df77a59adaac86e28723f4` |
| R17 | `checkpoint-129.tar` | 9.10 | `f235f58fcc00eafa50c0de126321398bfe114ea5ff077f9b3d6158869f8d0a41` |
| R18 | `checkpoint-129.tar` | 9.10 | `5e3f15826cbda99609334a88f0cd79c03f1836273bcb139e454b8f29f2aa4ab4` |
| R19 | `checkpoint-129.tar` | 9.10 | `b6182a4b031f67e8c772d90b1def6fc452aeccf542c5bcd2a474a9d5de0b5f32` |
| R20 | `checkpoint-129.tar` | 9.10 | `4193d2beab4c4d5839d6aec960c4282dddef1a21b80b3df1b45dad1843f646ba` |
| R21 | `checkpoint-129.tar` | 9.10 | `8b3989c0303dbdb644cdc37fecca29fc7cb023d814f803083702d52f0a53c180` |
| R22 | `checkpoint-129.tar` | 9.10 | `9932240f96323747fbf964ca0fca2c90f2dcb259e8dad5c49c47391cf26d5ec4` |
| R23 | `checkpoint-129.tar` | 9.10 | `19b8f784ce6cf1d64986cef2867573012320691286fa811f832cfb8d96f52f07` |
| R24 | `checkpoint-129.tar` | 9.10 | `54b123198e3d27a4ead5d6fef5af353dbc8ce1b196adfc85aff1c441acc2d692` |
| R25 | `checkpoint-129.tar` | 9.10 | `fb0fadf55867d839893b3b5321cb419909da9674aa1bd7aacd27e35bc3a6d8c2` |
| R26 | `checkpoint-129.tar` | 9.10 | `d5920ffcb6bee7f8de522528d114036bc51a5d5d8b42e23c047d56c0bfe08a19` |
| R27 | `checkpoint-129.tar` | 9.10 | `44c8aca0612ac42ee130028f6b7c77290a66b3d542dff685a58e1fc9320a58ba` |
| R28 | `checkpoint-20.tar` | 9.10 | `341bf01209a2c2663c4788de33a9d89f4ff494ce41871756a7c97e0d202cd793` |
| R28 | `checkpoint-40.tar` | 9.10 | `929a7aa381658a54ac89cbc3989c5f383c1ed296fdd24afa87303e8edf118558` |
| R28 | `checkpoint-60.tar` | 9.10 | `f5358f634abd26e2bddfbbaa32eb866e2baff64cbfa3b31638b4ca2c56f7a0d2` |
| R28 | `checkpoint-80.tar` | 9.10 | `2f43629c0d105f9c9723ddf10a6891bd7a0960c589dda1976ad3ae659cdfdd3a` |
| R28 | `checkpoint-100.tar` | 9.10 | `1c6a3b757c6605a1888cf32d7651a83025c84b2ab433e0f1f5980222bd1d90f3` |
| R28 | `checkpoint-120.tar` | 9.10 | `676515a9273727e3ecb467eec0375db0c2e8fecd6399e594d13968c2dcfbe571` |
| R28 | `checkpoint-129.tar` | 9.10 | `c8afa625fc0db07400543f7a5cde89f806203ce8deba36e48f3ffff2b626af46` |
| R29 | `checkpoint-20.tar` | 9.10 | `fadad0484d88e1e5d681e3aad77e395eb47f603c07bd3bf376066f9dc62b8cc4` |
| R29 | `checkpoint-40.tar` | 9.10 | `468578e5367e7d7424a1a3709f4dbff43be304fe9d7f12ec5a31829483419a49` |
| R29 | `checkpoint-60.tar` | 9.10 | `b67135cbfb9da0eea1701fb9d99bf310989dc029a019bf8f02551795c2901839` |
| R29 | `checkpoint-80.tar` | 9.10 | `e3c972a1cceaf951e0c4d7778fa29f9501705e476734b69f23d0d981a1fcd584` |
| R29 | `checkpoint-100.tar` | 9.10 | `ed6fc5a814b96616b2e85dfa557d6cbc2d790aa970ab31ec897238efa02553e4` |
| R29 | `checkpoint-120.tar` | 9.10 | `fdd34d1d58e736e275e90e3e7fc7c46a4f484104c395c3ef7cc3696fdd47915e` |
| R29 | `checkpoint-129.tar` | 9.10 | `dfae0fe6c70ef1a73b53a2a30045a9ead4b2788e6a4fafc2f799e7f59fcc9766` |
| R30 | `checkpoint-129.tar` | 9.10 | `f8d3c75e3a179e6bfcc39789bb0339084be0a1fcb842b03b6b46c91b899b0b02` |
| R31 | `checkpoint-129.tar` | 9.10 | `768f71108a3064606ae56dff368131d254f2b0ddadfebc25ea0a4b978bdd0ac1` |
| R32 | `checkpoint-129.tar` | 9.10 | `ccaaa719319dcd653f92967400b753a5f8c04cd7b99275dfda1976ed83d16817` |
| R33 | `checkpoint-129.tar` | 9.10 | `8e553e7bd0829a65bad4102427b999c4b44b0d58aec3d819973dd5e18f924461` |
| R34 | `checkpoint-129.tar` | 9.10 | `02e99923cc6ac0423536c12ee42b8a157527de5c805a55b6d330f7b229226e8f` |
| R35 | `checkpoint-129.tar` | 9.10 | `bc2a9c49b879b620d8d7f10c7ec886160207b1870f2f85bcc77878f2e3e55b4c` |
| R36 | `checkpoint-129.tar` | 9.10 | `b8515ec52c543b0a4c40631f4bb2b1aedd878297085332c8ab9948bd37b2282f` |
| R37 | `checkpoint-129.tar` | 9.10 | `c24dfd046d9d95696678159c57032dc3155e89e250269a88d70173bb3266add7` |
| R38 | `checkpoint-129.tar` | 9.10 | `f7604244e84f321cad17ae4f75db2c1dc3372aa32983b07d01ada59efd81ea79` |
| R39 | `checkpoint-129.tar` | 9.10 | `9866b54db85e71605f780e7d8257f5b4a089ca9ee5bbea991cb286832dc1cc70` |
| R40 | `checkpoint-129.tar` | 9.10 | `e7b12cc1888dee4f24c6b26f94c8032e6bb7afd89ded57939b2b990c88450904` |
| R41 | `checkpoint-129.tar` | 9.10 | `71814d198d20bb12346c40b4a1ac0ef1715b07f616a0bf2a33623fb919f1fc92` |
| R42 | `checkpoint-129.tar` | 9.10 | `7c6ab0c152f3a3fe79ca3381b4a5ce43ea037c6eeadda0fa153c5d0bc4851a79` |
| R43 | `checkpoint-129.tar` | 9.10 | `9b59ea0542a3a5ff4799c0d3e1330851492b08a5faa85cfb29fa6d4330998ee0` |
| R44 | `checkpoint-129.tar` | 9.10 | `a68fca58b594a0d188c3ccfeae961dc4daf935f9ba18896d7080f2382ad3a8b8` |
| R45 | `checkpoint-129.tar` | 9.10 | `76eaff848557ac62891bbf7a36d46438d95bd92b5e1e24f4d6cc69042d511521` |
