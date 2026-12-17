# Experiment results (TEON-0158)

Reference: `baseline`. Seeds are matched pairwise; differences are variant minus reference. Verdict rule as in `paired.py`.

## Headline metrics, median [p10 - p90] (sd) over seeds

| variant | seeds | population end/start | employed / workforce | active / workforce | needs satisfaction (unweighted mean) | capacity utilisation (all capacity) | household income / basket cost | countries <50% / <10% (of 4 x seeds) | ledger violations |
|---|---|---|---|---|---|---|---|---|---|
| baseline | 100 | 0.793 [0.692 - 0.883] (0.082) | 0.356 [0.337 - 0.376] (0.016) | 0.356 [0.337 - 0.376] (0.016) | 0.723 [0.664 - 0.774] (0.046) | 0.181 [0.150 - 0.205] (0.021) | 0.560 [0.462 - 0.662] (0.079) | 26 / 0 | 0 |
| cons-x0.5 | 100 | 1.019 [0.922 - 1.111] (0.089) | 0.209 [0.199 - 0.221] (0.009) | 0.209 [0.199 - 0.221] (0.009) | 0.845 [0.784 - 0.895] (0.046) | 0.131 [0.112 - 0.147] (0.014) | 0.725 [0.606 - 0.823] (0.089) | 3 / 0 | 0 |
| cons-x1.5 | 100 | 0.618 [0.539 - 0.700] (0.062) | 0.458 [0.431 - 0.489] (0.023) | 0.458 [0.431 - 0.489] (0.023) | 0.636 [0.580 - 0.692] (0.041) | 0.192 [0.165 - 0.215] (0.021) | 0.470 [0.379 - 0.559] (0.070) | 79 / 0 | 0 |
| cons-x2 | 100 | 0.516 [0.458 - 0.583] (0.051) | 0.542 [0.506 - 0.583] (0.031) | 0.542 [0.506 - 0.583] (0.031) | 0.576 [0.530 - 0.620] (0.038) | 0.196 [0.169 - 0.221] (0.022) | 0.411 [0.332 - 0.510] (0.068) | 171 / 0 | 0 |
| demand-all-goods | 100 | 0.756 [0.656 - 0.848] (0.077) | 0.381 [0.361 - 0.403] (0.016) | 0.381 [0.361 - 0.403] (0.016) | 0.713 [0.639 - 0.764] (0.050) | 0.188 [0.159 - 0.212] (0.020) | 0.502 [0.417 - 0.625] (0.082) | 31 / 0 | 0 |
| gp-mid | 100 | 0.803 [0.688 - 0.896] (0.085) | 0.362 [0.334 - 0.383] (0.018) | 0.362 [0.334 - 0.383] (0.018) | 0.727 [0.663 - 0.780] (0.049) | 0.187 [0.156 - 0.211] (0.022) | 0.519 [0.432 - 0.620] (0.073) | 25 / 0 | 0 |
| own-A | 100 | 0.790 [0.676 - 0.876] (0.083) | 0.349 [0.328 - 0.373] (0.018) | 0.349 [0.328 - 0.373] (0.018) | 0.710 [0.648 - 0.771] (0.049) | 0.178 [0.146 - 0.203] (0.022) | 0.536 [0.447 - 0.646] (0.082) | 26 / 0 | 0 |
| own-C | 100 | 0.356 [0.277 - 0.477] (0.076) | 0.220 [0.171 - 0.267] (0.036) | 0.220 [0.171 - 0.267] (0.036) | 0.460 [0.368 - 0.558] (0.075) | 0.059 [0.036 - 0.088] (0.020) | 0.395 [0.290 - 0.511] (0.088) | 324 / 0 | 0 |
| price-cover-20 | 100 | 0.401 [0.360 - 0.447] (0.036) | 0.202 [0.189 - 0.219] (0.012) | 0.202 [0.189 - 0.219] (0.012) | 0.512 [0.470 - 0.548] (0.030) | 0.058 [0.050 - 0.068] (0.007) | 0.396 [0.364 - 0.435] (0.028) | 354 / 0 | 0 |
| price-cover-5 | 100 | 0.820 [0.711 - 0.912] (0.085) | 0.371 [0.348 - 0.389] (0.017) | 0.371 [0.348 - 0.389] (0.017) | 0.732 [0.668 - 0.786] (0.046) | 0.192 [0.164 - 0.222] (0.023) | 0.541 [0.449 - 0.643] (0.076) | 20 / 0 | 0 |
| proc-jobs-x2 | 100 | 0.791 [0.682 - 0.885] (0.083) | 0.358 [0.330 - 0.377] (0.018) | 0.358 [0.330 - 0.377] (0.018) | 0.723 [0.654 - 0.773] (0.047) | 0.117 [0.096 - 0.131] (0.014) | 0.563 [0.469 - 0.655] (0.076) | 26 / 0 | 0 |
| raw-cap-x0.5 | 100 | 0.643 [0.555 - 0.719] (0.066) | 0.331 [0.304 - 0.346] (0.017) | 0.331 [0.304 - 0.346] (0.017) | 0.637 [0.584 - 0.687] (0.040) | 0.180 [0.153 - 0.204] (0.020) | 0.466 [0.386 - 0.557] (0.066) | 71 / 0 | 0 |
| spend-0 | 100 | 0.116 [0.116 - 0.116] (0.000) | 0.000 [0.000 - 0.000] (0.000) | 0.000 [0.000 - 0.000] (0.000) | 0.009 [0.009 - 0.009] (0.000) | 0.000 [0.000 - 0.000] (0.000) | 0.000 [0.000 - 0.000] (0.000) | 400 / 0 | 0 |
| spend-500 | 100 | 0.733 [0.641 - 0.811] (0.070) | 0.323 [0.303 - 0.340] (0.015) | 0.323 [0.303 - 0.340] (0.015) | 0.699 [0.636 - 0.742] (0.045) | 0.154 [0.131 - 0.173] (0.017) | 0.534 [0.443 - 0.626] (0.074) | 32 / 0 | 0 |
| tax-0 | 100 | 0.801 [0.692 - 0.888] (0.081) | 0.364 [0.340 - 0.384] (0.017) | 0.364 [0.340 - 0.384] (0.017) | 0.731 [0.663 - 0.779] (0.046) | 0.187 [0.157 - 0.210] (0.021) | 0.569 [0.466 - 0.662] (0.077) | 23 / 0 | 0 |
| tax-40 | 100 | 0.774 [0.671 - 0.869] (0.083) | 0.337 [0.316 - 0.357] (0.016) | 0.337 [0.316 - 0.357] (0.016) | 0.708 [0.645 - 0.756] (0.047) | 0.168 [0.141 - 0.193] (0.021) | 0.546 [0.452 - 0.664] (0.085) | 30 / 0 | 0 |
| wage-min-200 | 100 | 0.787 [0.689 - 0.876] (0.080) | 0.356 [0.336 - 0.373] (0.016) | 0.356 [0.336 - 0.373] (0.016) | 0.723 [0.659 - 0.773] (0.046) | 0.182 [0.151 - 0.204] (0.020) | 0.565 [0.461 - 0.657] (0.077) | 25 / 0 | 0 |
| wage-share-500 | 100 | 0.766 [0.649 - 0.865] (0.082) | 0.337 [0.316 - 0.355] (0.016) | 0.337 [0.316 - 0.355] (0.016) | 0.704 [0.649 - 0.762] (0.046) | 0.166 [0.140 - 0.193] (0.021) | 0.548 [0.445 - 0.673] (0.087) | 31 / 0 | 0 |
| wage-share-850 | 100 | 0.818 [0.701 - 0.917] (0.088) | 0.373 [0.350 - 0.393] (0.018) | 0.373 [0.350 - 0.393] (0.018) | 0.734 [0.670 - 0.785] (0.048) | 0.197 [0.161 - 0.224] (0.023) | 0.581 [0.491 - 0.675] (0.072) | 22 / 0 | 0 |
| workforce-450 | 100 | 0.790 [0.690 - 0.884] (0.083) | 0.477 [0.446 - 0.506] (0.023) | 0.477 [0.446 - 0.506] (0.023) | 0.724 [0.663 - 0.780] (0.049) | 0.181 [0.154 - 0.207] (0.022) | 0.557 [0.465 - 0.653] (0.081) | 23 / 0 | 0 |

## Paired differences against the reference (median of per-seed differences, 95% bootstrap CI, up/down seeds)

| variant | metric | median diff | 95% CI | up/down | verdict |
|---|---|---|---|---|---|
| cons-x0.5 | population end/start | +0.2284 | [+0.2102, +0.2425] | 100/0 | clear rise |
| cons-x0.5 | employed / workforce | -0.1469 | [-0.1507, -0.1427] | 0/100 | clear fall |
| cons-x0.5 | active / workforce | -0.1469 | [-0.1507, -0.1427] | 0/100 | clear fall |
| cons-x0.5 | needs satisfaction (unweighted mean) | +0.1200 | [+0.1129, +0.1244] | 100/0 | clear rise |
| cons-x1.5 | population end/start | -0.1665 | [-0.1721, -0.1579] | 0/100 | clear fall |
| cons-x1.5 | employed / workforce | +0.1010 | [+0.0962, +0.1061] | 100/0 | clear rise |
| cons-x1.5 | active / workforce | +0.1010 | [+0.0962, +0.1061] | 100/0 | clear rise |
| cons-x1.5 | needs satisfaction (unweighted mean) | -0.0876 | [-0.0897, -0.0851] | 0/100 | clear fall |
| cons-x2 | population end/start | -0.2699 | [-0.2751, -0.2626] | 0/100 | clear fall |
| cons-x2 | employed / workforce | +0.1873 | [+0.1814, +0.1913] | 100/0 | clear rise |
| cons-x2 | active / workforce | +0.1873 | [+0.1814, +0.1913] | 100/0 | clear rise |
| cons-x2 | needs satisfaction (unweighted mean) | -0.1446 | [-0.1482, -0.1406] | 0/100 | clear fall |
| demand-all-goods | population end/start | -0.0371 | [-0.0397, -0.0338] | 2/98 | clear fall |
| demand-all-goods | employed / workforce | +0.0246 | [+0.0220, +0.0269] | 99/1 | clear rise |
| demand-all-goods | active / workforce | +0.0246 | [+0.0220, +0.0269] | 99/1 | clear rise |
| demand-all-goods | needs satisfaction (unweighted mean) | -0.0141 | [-0.0168, -0.0117] | 7/93 | clear fall |
| gp-mid | population end/start | +0.0043 | [+0.0017, +0.0069] | 66/33 | not distinguishable |
| gp-mid | employed / workforce | +0.0044 | [+0.0023, +0.0058] | 66/34 | not distinguishable |
| gp-mid | active / workforce | +0.0044 | [+0.0023, +0.0058] | 66/34 | not distinguishable |
| gp-mid | needs satisfaction (unweighted mean) | +0.0008 | [-0.0004, +0.0022] | 58/42 | not distinguishable |
| own-A | population end/start | -0.0058 | [-0.0122, -0.0024] | 35/65 | not distinguishable |
| own-A | employed / workforce | -0.0087 | [-0.0113, -0.0058] | 32/68 | not distinguishable |
| own-A | active / workforce | -0.0087 | [-0.0113, -0.0058] | 32/68 | not distinguishable |
| own-A | needs satisfaction (unweighted mean) | -0.0113 | [-0.0146, -0.0090] | 19/81 | clear fall |
| own-C | population end/start | -0.4226 | [-0.4483, -0.3980] | 0/100 | clear fall |
| own-C | employed / workforce | -0.1397 | [-0.1503, -0.1273] | 0/100 | clear fall |
| own-C | active / workforce | -0.1397 | [-0.1503, -0.1273] | 0/100 | clear fall |
| own-C | needs satisfaction (unweighted mean) | -0.2552 | [-0.2896, -0.2412] | 0/100 | clear fall |
| price-cover-20 | population end/start | -0.3914 | [-0.3974, -0.3788] | 0/100 | clear fall |
| price-cover-20 | employed / workforce | -0.1533 | [-0.1560, -0.1497] | 0/100 | clear fall |
| price-cover-20 | active / workforce | -0.1533 | [-0.1560, -0.1497] | 0/100 | clear fall |
| price-cover-20 | needs satisfaction (unweighted mean) | -0.2100 | [-0.2138, -0.2067] | 0/100 | clear fall |
| price-cover-5 | population end/start | +0.0220 | [+0.0205, +0.0259] | 99/1 | clear rise |
| price-cover-5 | employed / workforce | +0.0126 | [+0.0112, +0.0142] | 97/3 | clear rise |
| price-cover-5 | active / workforce | +0.0126 | [+0.0112, +0.0142] | 97/3 | clear rise |
| price-cover-5 | needs satisfaction (unweighted mean) | +0.0072 | [+0.0054, +0.0096] | 88/12 | clear rise |
| proc-jobs-x2 | population end/start | -0.0044 | [-0.0063, +0.0003] | 42/58 | not distinguishable |
| proc-jobs-x2 | employed / workforce | -0.0005 | [-0.0026, +0.0012] | 48/52 | not distinguishable |
| proc-jobs-x2 | active / workforce | -0.0005 | [-0.0026, +0.0012] | 48/52 | not distinguishable |
| proc-jobs-x2 | needs satisfaction (unweighted mean) | -0.0044 | [-0.0062, -0.0013] | 34/66 | not distinguishable |
| raw-cap-x0.5 | population end/start | -0.1481 | [-0.1533, -0.1421] | 0/100 | clear fall |
| raw-cap-x0.5 | employed / workforce | -0.0295 | [-0.0312, -0.0263] | 2/98 | clear fall |
| raw-cap-x0.5 | active / workforce | -0.0295 | [-0.0312, -0.0263] | 2/98 | clear fall |
| raw-cap-x0.5 | needs satisfaction (unweighted mean) | -0.0872 | [-0.0900, -0.0851] | 0/100 | clear fall |
| spend-0 | population end/start | -0.6770 | [-0.6980, -0.6622] | 0/100 | clear fall |
| spend-0 | employed / workforce | -0.3560 | [-0.3622, -0.3539] | 0/100 | clear fall |
| spend-0 | active / workforce | -0.3560 | [-0.3622, -0.3539] | 0/100 | clear fall |
| spend-0 | needs satisfaction (unweighted mean) | -0.7135 | [-0.7271, -0.7048] | 0/100 | clear fall |
| spend-500 | population end/start | -0.0593 | [-0.0651, -0.0551] | 0/100 | clear fall |
| spend-500 | employed / workforce | -0.0336 | [-0.0379, -0.0299] | 1/99 | clear fall |
| spend-500 | active / workforce | -0.0336 | [-0.0379, -0.0299] | 1/99 | clear fall |
| spend-500 | needs satisfaction (unweighted mean) | -0.0291 | [-0.0333, -0.0231] | 5/95 | clear fall |
| tax-0 | population end/start | +0.0046 | [+0.0012, +0.0062] | 68/32 | not distinguishable |
| tax-0 | employed / workforce | +0.0047 | [+0.0027, +0.0075] | 73/27 | clear rise |
| tax-0 | active / workforce | +0.0047 | [+0.0027, +0.0075] | 73/27 | clear rise |
| tax-0 | needs satisfaction (unweighted mean) | +0.0009 | [-0.0018, +0.0034] | 54/46 | not distinguishable |
| tax-40 | population end/start | -0.0200 | [-0.0231, -0.0165] | 7/93 | clear fall |
| tax-40 | employed / workforce | -0.0180 | [-0.0206, -0.0164] | 1/99 | clear fall |
| tax-40 | active / workforce | -0.0180 | [-0.0206, -0.0164] | 1/99 | clear fall |
| tax-40 | needs satisfaction (unweighted mean) | -0.0157 | [-0.0190, -0.0139] | 6/94 | clear fall |
| wage-min-200 | population end/start | -0.0009 | [-0.0036, +0.0005] | 44/55 | not distinguishable |
| wage-min-200 | employed / workforce | -0.0014 | [-0.0032, +0.0014] | 47/53 | not distinguishable |
| wage-min-200 | active / workforce | -0.0014 | [-0.0032, +0.0014] | 47/53 | not distinguishable |
| wage-min-200 | needs satisfaction (unweighted mean) | -0.0024 | [-0.0041, +0.0001] | 41/59 | not distinguishable |
| wage-share-500 | population end/start | -0.0287 | [-0.0314, -0.0233] | 4/96 | clear fall |
| wage-share-500 | employed / workforce | -0.0212 | [-0.0235, -0.0183] | 2/98 | clear fall |
| wage-share-500 | active / workforce | -0.0212 | [-0.0235, -0.0183] | 2/98 | clear fall |
| wage-share-500 | needs satisfaction (unweighted mean) | -0.0167 | [-0.0191, -0.0128] | 4/96 | clear fall |
| wage-share-850 | population end/start | +0.0234 | [+0.0194, +0.0264] | 98/2 | clear rise |
| wage-share-850 | employed / workforce | +0.0168 | [+0.0147, +0.0180] | 98/2 | clear rise |
| wage-share-850 | active / workforce | +0.0168 | [+0.0147, +0.0180] | 98/2 | clear rise |
| wage-share-850 | needs satisfaction (unweighted mean) | +0.0081 | [+0.0054, +0.0100] | 90/10 | clear rise |
| workforce-450 | population end/start | -0.0016 | [-0.0026, +0.0009] | 44/55 | not distinguishable |
| workforce-450 | employed / workforce | +0.1176 | [+0.1154, +0.1207] | 100/0 | clear rise |
| workforce-450 | active / workforce | +0.1176 | [+0.1154, +0.1207] | 100/0 | clear rise |
| workforce-450 | needs satisfaction (unweighted mean) | -0.0007 | [-0.0025, +0.0021] | 47/53 | not distinguishable |

## Per country (countries analysed separately), median over seeds of pop end/start, needs, employment; countries below 50% of start

| variant | country 1 | country 2 | country 3 | country 4 |
|---|---|---|---|---|
| baseline | 0.77 / 0.69 / 0.34 (7) | 0.80 / 0.71 / 0.37 (5) | 0.81 / 0.72 / 0.37 (9) | 0.86 / 0.74 / 0.37 (5) |
| cons-x0.5 | 1.08 / 0.86 / 0.21 (0) | 1.08 / 0.88 / 0.21 (2) | 1.09 / 0.89 / 0.21 (0) | 1.09 / 0.90 / 0.21 (1) |
| cons-x1.5 | 0.62 / 0.61 / 0.44 (22) | 0.62 / 0.62 / 0.47 (20) | 0.64 / 0.63 / 0.46 (28) | 0.68 / 0.65 / 0.45 (9) |
| cons-x2 | 0.52 / 0.56 / 0.52 (43) | 0.50 / 0.57 / 0.56 (51) | 0.52 / 0.57 / 0.56 (49) | 0.58 / 0.59 / 0.54 (28) |
| demand-all-goods | 0.74 / 0.67 / 0.38 (9) | 0.74 / 0.70 / 0.39 (7) | 0.77 / 0.71 / 0.39 (11) | 0.83 / 0.73 / 0.39 (4) |
| gp-mid | 0.78 / 0.69 / 0.35 (7) | 0.79 / 0.71 / 0.37 (4) | 0.82 / 0.72 / 0.36 (10) | 0.88 / 0.75 / 0.37 (4) |
| own-A | 0.77 / 0.68 / 0.34 (9) | 0.78 / 0.71 / 0.35 (4) | 0.82 / 0.71 / 0.35 (8) | 0.85 / 0.74 / 0.35 (5) |
| own-C | 0.30 / 0.39 / 0.18 (85) | 0.29 / 0.38 / 0.18 (87) | 0.33 / 0.43 / 0.20 (77) | 0.33 / 0.43 / 0.20 (75) |
| price-cover-20 | 0.39 / 0.50 / 0.20 (88) | 0.40 / 0.50 / 0.20 (92) | 0.41 / 0.51 / 0.20 (88) | 0.43 / 0.53 / 0.21 (86) |
| price-cover-5 | 0.80 / 0.70 / 0.36 (6) | 0.82 / 0.73 / 0.38 (3) | 0.85 / 0.73 / 0.38 (6) | 0.89 / 0.75 / 0.38 (5) |
| proc-jobs-x2 | 0.78 / 0.70 / 0.35 (7) | 0.78 / 0.72 / 0.36 (5) | 0.81 / 0.72 / 0.37 (9) | 0.87 / 0.75 / 0.36 (5) |
| raw-cap-x0.5 | 0.63 / 0.61 / 0.32 (20) | 0.62 / 0.63 / 0.34 (18) | 0.66 / 0.64 / 0.34 (24) | 0.70 / 0.65 / 0.33 (9) |
| spend-0 | 0.12 / 0.01 / 0.00 (100) | 0.12 / 0.01 / 0.00 (100) | 0.12 / 0.01 / 0.00 (100) | 0.12 / 0.01 / 0.00 (100) |
| spend-500 | 0.73 / 0.67 / 0.31 (9) | 0.75 / 0.70 / 0.32 (6) | 0.76 / 0.70 / 0.33 (12) | 0.79 / 0.72 / 0.32 (5) |
| tax-0 | 0.78 / 0.69 / 0.35 (7) | 0.81 / 0.72 / 0.37 (3) | 0.82 / 0.72 / 0.37 (8) | 0.87 / 0.75 / 0.37 (5) |
| tax-40 | 0.75 / 0.67 / 0.32 (8) | 0.76 / 0.69 / 0.34 (7) | 0.77 / 0.70 / 0.34 (11) | 0.84 / 0.73 / 0.34 (4) |
| wage-min-200 | 0.77 / 0.69 / 0.34 (7) | 0.79 / 0.71 / 0.36 (4) | 0.82 / 0.72 / 0.37 (9) | 0.86 / 0.74 / 0.36 (5) |
| wage-share-500 | 0.73 / 0.67 / 0.32 (7) | 0.76 / 0.70 / 0.34 (7) | 0.78 / 0.71 / 0.34 (12) | 0.82 / 0.72 / 0.34 (5) |
| wage-share-850 | 0.79 / 0.70 / 0.36 (7) | 0.83 / 0.73 / 0.38 (3) | 0.84 / 0.73 / 0.38 (8) | 0.88 / 0.76 / 0.37 (4) |
| workforce-450 | 0.77 / 0.69 / 0.46 (6) | 0.79 / 0.72 / 0.48 (4) | 0.81 / 0.72 / 0.49 (8) | 0.86 / 0.74 / 0.48 (5) |
