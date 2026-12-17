using System;
using System.Linq;
using System.Collections.Immutable;
using Imperium.Core.Numerics;
using Imperium.Core.Random;

namespace Imperium.Sim.World;

/// <summary>
/// Deterministic M1 world: a 48x32 cell grid cut into 24 provinces by an integer Voronoi diagram around jittered sites
/// on a 6x4 lattice. Provinces are dealt to countries in lattice snake order, so each country is contiguous (see DealingOrder for when the map breaks a lattice link).
/// Integer arithmetic only; every collection is built and visited in id order.
/// </summary>
public static class WorldGenerator
{
    public const int Width = 48;
    public const int Height = 32;
    public const int SiteColumns = 6;
    public const int SiteRows = 4;
    public const int ProvinceCount = SiteColumns * SiteRows;
    public const int SettlementTarget = 14;
    public const int MaxRichness = 5;
    public const int MaxCountries = ProvinceCount;

    public static readonly ImmutableArray<string> Terrains = ImmutableArray.Create("plains", "hills", "forest", "mountains", "steppe");

    private const int BlockSize = 8;
    private const int Jitter = 2;

    private static readonly string[] NamePrefixes = { "Ald", "Bren", "Cael", "Dor", "Eld", "Fen", "Gar", "Hal", "Isen", "Kor", "Lun", "Mor" };
    private static readonly string[] NameSuffixes = { "mark", "wick", "ford", "haven", "dale", "stead", "burg", "moor" };

    private static readonly int[][] TerrainDeposits =
    {
        new[] { Goods.Grain, Goods.Wool, Goods.Wood },
        new[] { Goods.Stone, Goods.Ore, Goods.Wool },
        new[] { Goods.Wood, Goods.Grain, Goods.Wool },
        new[] { Goods.Ore, Goods.Stone },
        new[] { Goods.Wool, Goods.Grain, Goods.Stone },
    };

    /// <summary>The goods every country is guaranteed a deposit of when the ruleset does not say otherwise: the grain and wood a country cannot do without while it has no trade.</summary>
    public static ImmutableArray<int> DefaultGuaranteedDeposits { get; } = ImmutableArray.Create(Goods.Grain, Goods.Wood);

    public static WorldInfo Generate(ulong seed, int countryCount) => Generate(seed, countryCount, DefaultGuaranteedDeposits);

    /// <summary>
    /// Generates the world. Every good in <paramref name="guaranteedDeposits"/> (raw goods only) is made available in each country: where no province of a country has a deposit of it,
    /// one is added to the country's lowest-numbered province whose terrain can hold it (else its lowest-numbered province) at middling richness. No randomness is involved, so the result depends on the seed alone.
    /// </summary>
    public static WorldInfo Generate(ulong seed, int countryCount, ImmutableArray<int> guaranteedDeposits)
    {
        if (guaranteedDeposits.IsDefault) throw new ArgumentException("Guaranteed deposits must be initialized", nameof(guaranteedDeposits));
        if (countryCount is < 1 or > MaxCountries) throw new ArgumentOutOfRangeException(nameof(countryCount), $"countryCount must be 1..{MaxCountries}");

        int[] cells = BuildCells(seed);
        int[] cellCount = new int[ProvinceCount + 1];
        long[] sumX = new long[ProvinceCount + 1];
        long[] sumY = new long[ProvinceCount + 1];
        bool[] coastal = new bool[ProvinceCount + 1];
        bool[,] adjacent = new bool[ProvinceCount + 1, ProvinceCount + 1];
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                int p = cells[y * Width + x];
                cellCount[p]++;
                sumX[p] += x;
                sumY[p] += y;
                if (x == 0 || y == 0 || x == Width - 1 || y == Height - 1) coastal[p] = true;
                if (x + 1 < Width) Link(adjacent, p, cells[y * Width + x + 1]);
                if (y + 1 < Height) Link(adjacent, p, cells[(y + 1) * Width + x]);
            }
        }

        int[] owners = AssignOwners(countryCount, adjacent);

        int[] centerX = new int[ProvinceCount + 1];
        int[] centerY = new int[ProvinceCount + 1];
        for (int p = 1; p <= ProvinceCount; p++) NearestCell(cells, p, (int)(sumX[p] / cellCount[p]), (int)(sumY[p] / cellCount[p]), out centerX[p], out centerY[p]);

        Rng terrainRng = Rng.Derive(seed, SystemIds.WorldGenGeography, 1, 0);
        int[] terrain = new int[ProvinceCount + 1];
        bool[] river = new bool[ProvinceCount + 1];
        for (int p = 1; p <= ProvinceCount; p++)
        {
            int roll = terrainRng.NextInt(100);
            terrain[p] = roll < 30 ? 0 : roll < 55 ? 1 : roll < 75 ? 2 : roll < 90 ? 3 : 4;
            river[p] = terrainRng.Chance(1, 3);
        }

        Rng depositRng = Rng.Derive(seed, SystemIds.WorldGenGeography, 2, 0);
        var deposits = new DepositInfo[ProvinceCount + 1][];
        for (int p = 1; p <= ProvinceCount; p++) deposits[p] = BuildDeposits(ref depositRng, terrain[p], coastal[p] || river[p]);
        EnsureFoodPerCountry(owners, countryCount, deposits);
        EnsureGuaranteedDeposits(owners, countryCount, deposits, terrain, guaranteedDeposits);

        Rng nameRng = Rng.Derive(seed, SystemIds.WorldGenGeography, 3, 0);
        int[] names = Shuffle(ref nameRng, NamePrefixes.Length * NameSuffixes.Length);

        int[] settlementProvince = PlaceSettlements(seed, owners, countryCount, out bool[] isCapital);
        var settlements = ImmutableArray.CreateBuilder<SettlementInfo>(settlementProvince.Length);
        Rng settlementRng = Rng.Derive(seed, SystemIds.WorldGenGeography, 4, 0);
        int[] provinceSettlement = new int[ProvinceCount + 1];
        int[] provincePopulation = new int[ProvinceCount + 1];
        for (int i = 0; i < settlementProvince.Length; i++)
        {
            int p = settlementProvince[i];
            string kind = isCapital[i] ? "city" : settlementRng.Chance(1, 3) ? "town" : "village";
            int population = kind == "city" ? 3000 + settlementRng.NextInt(2000) : kind == "town" ? 800 + settlementRng.NextInt(700) : 150 + settlementRng.NextInt(250);
            settlements.Add(new SettlementInfo(i + 1, NameAt(names, ProvinceCount + i), p, kind, population, centerX[p], centerY[p]));
            provinceSettlement[p] = i + 1;
            provincePopulation[p] = population;
        }

        var provinces = ImmutableArray.CreateBuilder<ProvinceInfo>(ProvinceCount);
        for (int p = 1; p <= ProvinceCount; p++)
        {
            var neighbours = ImmutableArray.CreateBuilder<int>();
            for (int q = 1; q <= ProvinceCount; q++)
            {
                if (adjacent[p, q]) neighbours.Add(q);
            }
            provinces.Add(new ProvinceInfo(
                p, NameAt(names, p - 1), owners[p], Terrains[terrain[p]], coastal[p], river[p], centerX[p], centerY[p], cellCount[p], provincePopulation[p],
                neighbours.ToImmutable(),
                provinceSettlement[p] == 0 ? ImmutableArray<int>.Empty : ImmutableArray.Create(provinceSettlement[p]),
                ImmutableArray.Create(deposits[p])));
        }

        return new WorldInfo(new WorldMap(Width, Height, ImmutableArray.Create(cells)), Goods.All, provinces.MoveToImmutable(), settlements.MoveToImmutable());
    }

    private static int[] BuildCells(ulong seed)
    {
        Rng rng = Rng.Derive(seed, SystemIds.WorldGenGeography, 0, 0);
        int[] siteX = new int[ProvinceCount];
        int[] siteY = new int[ProvinceCount];
        for (int row = 0; row < SiteRows; row++)
        {
            for (int col = 0; col < SiteColumns; col++)
            {
                int index = row * SiteColumns + col;
                siteX[index] = col * BlockSize + BlockSize / 2 + rng.NextInt(2 * Jitter + 1) - Jitter;
                siteY[index] = row * BlockSize + BlockSize / 2 + rng.NextInt(2 * Jitter + 1) - Jitter;
            }
        }

        int[] cells = new int[Width * Height];
        for (int y = 0; y < Height; y++)
        {
            for (int x = 0; x < Width; x++)
            {
                int best = 0;
                int bestDistance = int.MaxValue;
                for (int s = 0; s < ProvinceCount; s++)
                {
                    int dx = x - siteX[s];
                    int dy = y - siteY[s];
                    int distance = dx * dx + dy * dy;
                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        best = s;
                    }
                }
                cells[y * Width + x] = best + 1;
            }
        }
        RepairFragments(cells);
        return cells;
    }

    /// <summary>
    /// Integer Voronoi cells can leave a province with a detached sliver. Every component except the largest (ties: lowest first cell)
    /// is handed to the lowest-numbered neighbouring province; repeated until no province is split.
    /// </summary>
    private static void RepairFragments(int[] cells)
    {
        int[] label = new int[cells.Length];
        var stack = new System.Collections.Generic.Stack<int>();
        for (int pass = 0; pass < ProvinceCount * 4; pass++)
        {
            Array.Clear(label);
            var sizes = new System.Collections.Generic.List<int>();
            var owner = new System.Collections.Generic.List<int>();
            for (int start = 0; start < cells.Length; start++)
            {
                if (label[start] != 0) continue;
                int id = sizes.Count + 1;
                int province = cells[start];
                int size = 0;
                label[start] = id;
                stack.Push(start);
                while (stack.Count > 0)
                {
                    int cell = stack.Pop();
                    size++;
                    int x = cell % Width;
                    int y = cell / Width;
                    if (x > 0) Flood(cell - 1);
                    if (x + 1 < Width) Flood(cell + 1);
                    if (y > 0) Flood(cell - Width);
                    if (y + 1 < Height) Flood(cell + Width);
                }
                sizes.Add(size);
                owner.Add(province);

                void Flood(int next)
                {
                    if (label[next] != 0 || cells[next] != province) return;
                    label[next] = id;
                    stack.Push(next);
                }
            }

            int[] largest = new int[ProvinceCount + 1];
            for (int i = 0; i < sizes.Count; i++)
            {
                int province = owner[i];
                if (largest[province] == 0 || sizes[i] > sizes[largest[province] - 1]) largest[province] = i + 1;
            }

            bool changed = false;
            int[] next = (int[])cells.Clone();
            for (int cell = 0; cell < cells.Length; cell++)
            {
                if (largest[cells[cell]] == label[cell]) continue;
                int x = cell % Width;
                int y = cell / Width;
                int target = 0;
                if (x > 0) target = LowerForeign(target, cells[cell - 1], cells[cell]);
                if (x + 1 < Width) target = LowerForeign(target, cells[cell + 1], cells[cell]);
                if (y > 0) target = LowerForeign(target, cells[cell - Width], cells[cell]);
                if (y + 1 < Height) target = LowerForeign(target, cells[cell + Width], cells[cell]);
                if (target == 0) continue;
                next[cell] = target;
                changed = true;
            }
            if (!changed) return;
            Array.Copy(next, cells, cells.Length);
        }
        throw new InvalidOperationException("World generation could not repair fragmented provinces");
    }

    private static int LowerForeign(int current, int candidate, int own) =>
        candidate != own && (current == 0 || candidate < current) ? candidate : current;

    private static int[] AssignOwners(int countryCount, bool[,] adjacent)
    {
        int[] order = DealingOrder(adjacent);
        int[] owners = new int[ProvinceCount + 1];
        int baseSize = ProvinceCount / countryCount;
        int extra = ProvinceCount % countryCount;
        int country = 1;
        int remaining = baseSize + (extra > 0 ? 1 : 0);
        for (int k = 0; k < ProvinceCount; k++)
        {
            if (remaining == 0)
            {
                country++;
                remaining = baseSize + (country <= extra ? 1 : 0);
            }
            owners[order[k]] = country;
            remaining--;
        }
        return owners;
    }

    /// <summary>
    /// A path through every province in which consecutive provinces share a border on the map, so any run of it is contiguous.
    /// The lattice snake order is preferred (it is a path while the Voronoi diagram keeps all lattice neighbours adjacent); where jitter
    /// has severed one of its links, a depth-first search takes the first province of the snake order that still continues the path, then the lowest-numbered neighbours.
    /// </summary>
    private static int[] DealingOrder(bool[,] adjacent)
    {
        int[] snake = new int[ProvinceCount];
        int[] rank = new int[ProvinceCount + 1];
        for (int k = 0; k < ProvinceCount; k++)
        {
            int row = k / SiteColumns;
            int offset = k % SiteColumns;
            int col = row % 2 == 0 ? offset : SiteColumns - 1 - offset;
            snake[k] = row * SiteColumns + col + 1;
            rank[snake[k]] = k;
        }

        int[] path = new int[ProvinceCount];
        bool[] used = new bool[ProvinceCount + 1];
        path[0] = snake[0];
        used[snake[0]] = true;
        if (!Extend(1)) throw new InvalidOperationException("World generation found no path through all provinces");
        return path;

        bool Extend(int length)
        {
            if (length == ProvinceCount) return true;
            int from = path[length - 1];
            int[] candidates = new int[ProvinceCount];
            int count = 0;
            for (int q = 1; q <= ProvinceCount; q++)
            {
                if (!used[q] && adjacent[from, q]) candidates[count++] = q;
            }
            Array.Sort(candidates, 0, count, System.Collections.Generic.Comparer<int>.Create((a, b) => rank[a] != rank[b] ? rank[a].CompareTo(rank[b]) : a.CompareTo(b)));
            for (int i = 0; i < count; i++)
            {
                int q = candidates[i];
                used[q] = true;
                path[length] = q;
                if (Extend(length + 1)) return true;
                used[q] = false;
            }
            return false;
        }
    }

    private static void Link(bool[,] adjacent, int a, int b)
    {
        if (a == b) return;
        adjacent[a, b] = true;
        adjacent[b, a] = true;
    }

    private static void NearestCell(int[] cells, int province, int targetX, int targetY, out int x, out int y)
    {
        int bestDistance = int.MaxValue;
        x = 0;
        y = 0;
        for (int cy = 0; cy < Height; cy++)
        {
            for (int cx = 0; cx < Width; cx++)
            {
                if (cells[cy * Width + cx] != province) continue;
                int distance = (cx - targetX) * (cx - targetX) + (cy - targetY) * (cy - targetY);
                if (distance >= bestDistance) continue;
                bestDistance = distance;
                x = cx;
                y = cy;
            }
        }
    }

    private static DepositInfo[] BuildDeposits(ref Rng rng, int terrain, bool waterAccess)
    {
        int[] candidates = TerrainDeposits[terrain];
        int first = candidates[rng.NextInt(candidates.Length)];
        int second;
        do
        {
            second = candidates[rng.NextInt(candidates.Length)];
        }
        while (second == first);

        bool fish = waterAccess && rng.Chance(2, 3);
        int[] goods = fish ? new[] { first, second, Goods.Fish } : new[] { first, second };
        Array.Sort(goods);
        var result = new DepositInfo[goods.Length];
        for (int i = 0; i < goods.Length; i++) result[i] = new DepositInfo(goods[i], rng.NextInt(MaxRichness) + 1);
        return result;
    }

    private static void EnsureFoodPerCountry(int[] owners, int countryCount, DepositInfo[][] deposits)
    {
        for (int country = 1; country <= countryCount; country++)
        {
            int firstProvince = 0;
            bool hasFood = false;
            for (int p = 1; p <= ProvinceCount && !hasFood; p++)
            {
                if (owners[p] != country) continue;
                if (firstProvince == 0) firstProvince = p;
                foreach (DepositInfo deposit in deposits[p]) hasFood |= deposit.GoodId is Goods.Grain or Goods.Fish;
            }
            if (hasFood) continue;

            var list = new System.Collections.Generic.List<DepositInfo>(deposits[firstProvince]) { new DepositInfo(Goods.Grain, 3) };
            list.Sort((a, b) => a.GoodId.CompareTo(b.GoodId));
            deposits[firstProvince] = list.ToArray();
        }
    }

    private static void EnsureGuaranteedDeposits(int[] owners, int countryCount, DepositInfo[][] deposits, int[] terrain, ImmutableArray<int> guaranteed)
    {
        foreach (int good in guaranteed.Distinct().OrderBy(x => x))
        {
            for (int country = 1; country <= countryCount; country++)
            {
                int fitting = 0;
                int any = 0;
                bool present = false;
                for (int p = 1; p <= ProvinceCount && !present; p++)
                {
                    if (owners[p] != country) continue;
                    if (any == 0) any = p;
                    foreach (DepositInfo deposit in deposits[p]) present |= deposit.GoodId == good;
                    if (fitting == 0 && Array.IndexOf(TerrainDeposits[terrain[p]], good) >= 0) fitting = p;
                }
                if (present) continue;

                int target = fitting != 0 ? fitting : any;
                var list = new System.Collections.Generic.List<DepositInfo>(deposits[target]) { new DepositInfo(good, 3) };
                list.Sort((a, b) => a.GoodId.CompareTo(b.GoodId));
                deposits[target] = list.ToArray();
            }
        }
    }

    private static int[] PlaceSettlements(ulong seed, int[] owners, int countryCount, out bool[] isCapital)
    {
        long[] weights = new long[countryCount];
        for (int p = 1; p <= ProvinceCount; p++) weights[owners[p] - 1]++;
        long[] quota = new long[countryCount];
        Apportion.Split(SettlementTarget, weights, quota);

        var chosen = new System.Collections.Generic.List<(int Province, bool Capital)>();
        for (int country = 1; country <= countryCount; country++)
        {
            var own = new System.Collections.Generic.List<int>();
            for (int p = 1; p <= ProvinceCount; p++)
            {
                if (owners[p] == country) own.Add(p);
            }
            Rng rng = Rng.Derive(seed, SystemIds.WorldGenGeography, 5, (uint)country);
            int[] order = Shuffle(ref rng, own.Count);
            for (int i = 0; i < quota[country - 1]; i++) chosen.Add((own[order[i]], i == 0));
        }

        chosen.Sort((a, b) => a.Province.CompareTo(b.Province));
        int[] provinces = new int[chosen.Count];
        isCapital = new bool[chosen.Count];
        for (int i = 0; i < chosen.Count; i++)
        {
            provinces[i] = chosen[i].Province;
            isCapital[i] = chosen[i].Capital;
        }
        return provinces;
    }

    private static int[] Shuffle(ref Rng rng, int count)
    {
        int[] items = new int[count];
        for (int i = 0; i < count; i++) items[i] = i;
        for (int i = count - 1; i > 0; i--)
        {
            int j = rng.NextInt(i + 1);
            (items[i], items[j]) = (items[j], items[i]);
        }
        return items;
    }

    private static string NameAt(int[] shuffled, int index) => NamePrefixes[shuffled[index] / NameSuffixes.Length] + NameSuffixes[shuffled[index] % NameSuffixes.Length];
}
