#!/usr/bin/env python3
"""Independent reference of Imperium StateHasher (algorithm version 1)."""
import sys
sys.path.insert(0, __file__.rsplit("/", 1)[0])
from rng_reference import mix, GAMMA, M

OFFSET = 0xCBF29CE484222325


def fold(values):
    h = OFFSET
    for v in values:
        h = (mix(h ^ (v & M)) + GAMMA) & M
    return h


if __name__ == "__main__":
    print("empty        :", f"{fold([]):#018x}")
    print("[0]          :", f"{fold([0]):#018x}")
    print("[1]          :", f"{fold([1]):#018x}")
    print("[1,2,3]      :", f"{fold([1, 2, 3]):#018x}")
    print("[3,2,1]      :", f"{fold([3, 2, 1]):#018x}")
    print("[-1 as long] :", f"{fold([-1 & M]):#018x}")
    print("[-1 as int]  :", f"{fold([0xFFFFFFFF]):#018x}")
    print("[max u64]    :", f"{fold([M]):#018x}")
    print("[2^32 as fixed one]:", f"{fold([1 << 32]):#018x}")
    print("default hasher [1]:", f"{(mix(0 ^ 1) + GAMMA) & M:#018x}")
