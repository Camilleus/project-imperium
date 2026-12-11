#!/usr/bin/env python3
"""Independent reference of SplitMix64 and Imperium Rng.Derive/NextInt/NextFixed01/Chance (arbitrary-precision ints)."""
M = (1 << 64) - 1
GAMMA = 0x9E3779B97F4A7C15


def mix(z):
    z = ((z ^ (z >> 30)) * 0xBF58476D1CE4E5B9) & M
    z = ((z ^ (z >> 27)) * 0x94D049BB133111EB) & M
    return z ^ (z >> 31)


class Rng:
    def __init__(self, state):
        self.s = state & M

    def next(self):
        self.s = (self.s + GAMMA) & M
        return mix(self.s)

    def next_int(self, bound):
        limit = M - (M % bound) - 1
        while True:
            v = self.next()
            if v <= limit:
                return v % bound

    def fixed01(self):
        return self.next() >> 32

    def chance(self, n, d):
        if n <= 0:
            return False
        return n >= d or self.next_int(d) < n


def derive(seed, system, tick, partition):
    h = mix(seed ^ GAMMA)
    h = mix(h ^ system)
    h = mix(h ^ (tick & M))
    h = mix(h ^ partition)
    return Rng(h)


if __name__ == "__main__":
    for seed in (0, 1, 0x123456789ABCDEF0, M):
        r = Rng(seed)
        print(f"seed {seed:#x}:", ", ".join(f"{r.next():#018x}" for _ in range(4)))
    for args in ((0, 0, 0, 0), (42, 1, 1, 0), (42, 1, 2, 0), (42, 2, 1, 0), (42, 1, 1, 7), (M, 0xFFFFFFFF, -1, 0xFFFFFFFF)):
        r = derive(*args)
        print("derive", args, f"state={r.s:#018x}", f"first={Rng(r.s).next():#018x}")
    r = Rng(42); print("NextInt(10) x8 seed 42:", [r.next_int(10) for _ in range(8)])
    r = Rng(42); print("NextInt(1000000007) x4 seed 42:", [r.next_int(1000000007) for _ in range(4)])
    r = Rng(7); print("NextInt(2^31-1) x4 seed 7:", [r.next_int(2**31-1) for _ in range(4)])
    r = Rng(42); print("Fixed01 raw x4 seed 42:", [r.fixed01() for _ in range(4)])
    r = Rng(42); print("Chance(1,3) x16 seed 42:", [r.chance(1, 3) for _ in range(16)])
