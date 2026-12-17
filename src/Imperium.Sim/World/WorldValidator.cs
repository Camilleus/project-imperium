using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;

namespace Imperium.Sim.World;

/// <summary>Checks the structural invariants of a generated world. An empty result means the world is valid.</summary>
public static class WorldValidator
{
    public static ImmutableArray<string> Validate(WorldInfo world, int countryCount) => Validate(world, countryCount, default);

    /// <summary>Also requires a deposit of every good in <paramref name="guaranteedDeposits"/> in each country. A default array requires none.</summary>
    public static ImmutableArray<string> Validate(WorldInfo world, int countryCount, ImmutableArray<int> guaranteedDeposits)
    {
        var errors = new List<string>();
        void Fail(string message) => errors.Add(message);
        string N(int value) => value.ToString(CultureInfo.InvariantCulture);

        WorldMap map = world.Map;
        int provinceCount = world.Provinces.Length;
        if (map.Width < 1 || map.Height < 1 || map.CellProvince.Length != map.Width * map.Height)
        {
            Fail("map: cell array does not match dimensions");
            return errors.ToImmutableArray();
        }

        for (int i = 0; i < world.Goods.Length; i++)
        {
            GoodInfo good = world.Goods[i];
            if (good.Id != i + 1) Fail($"good {N(good.Id)}: ids must be sequential from 1");
            for (int j = 0; j < i; j++)
            {
                if (world.Goods[j].Key == good.Key) Fail($"good {N(good.Id)}: duplicate key {good.Key}");
            }
        }

        var cellCount = new int[provinceCount + 1];
        for (int c = 0; c < map.CellProvince.Length; c++)
        {
            int p = map.CellProvince[c];
            if (p < 1 || p > provinceCount) Fail($"map: cell {N(c)} references unknown province {N(p)}");
            else cellCount[p]++;
        }

        for (int p = 1; p <= provinceCount; p++)
        {
            if (cellCount[p] > 0 && !CellsAreConnected(map, p)) Fail($"province {N(p)}: cells are not connected");
        }

        var derivedAdjacency = new HashSet<(int, int)>();
        for (int y = 0; y < map.Height; y++)
        {
            for (int x = 0; x < map.Width; x++)
            {
                int p = map.CellProvince[y * map.Width + x];
                if (x + 1 < map.Width) AddEdge(derivedAdjacency, p, map.CellProvince[y * map.Width + x + 1]);
                if (y + 1 < map.Height) AddEdge(derivedAdjacency, p, map.CellProvince[(y + 1) * map.Width + x]);
            }
        }

        var countryProvinces = new int[countryCount + 1];
        var declaredEdges = new HashSet<(int, int)>();
        for (int i = 0; i < provinceCount; i++)
        {
            ProvinceInfo province = world.Provinces[i];
            string tag = "province " + N(province.Id);
            if (province.Id != i + 1) Fail($"{tag}: ids must be sequential from 1");
            if (province.Owner < 1 || province.Owner > countryCount) Fail($"{tag}: owner {N(province.Owner)} is not a country");
            else countryProvinces[province.Owner]++;
            if (province.CellCount != cellCount[province.Id] || province.CellCount < 1) Fail($"{tag}: cell count does not match the map");
            if (!WorldGenerator.Terrains.Contains(province.Terrain)) Fail($"{tag}: unknown terrain {province.Terrain}");
            if (string.IsNullOrWhiteSpace(province.Name)) Fail($"{tag}: empty name");
            if (province.CenterX < 0 || province.CenterX >= map.Width || province.CenterY < 0 || province.CenterY >= map.Height || map.CellProvince[province.CenterY * map.Width + province.CenterX] != province.Id)
            {
                Fail($"{tag}: center cell is not inside the province");
            }

            int previous = 0;
            foreach (int neighbour in province.Neighbours)
            {
                if (neighbour == province.Id) Fail($"{tag}: adjacent to itself");
                else if (neighbour < 1 || neighbour > provinceCount) Fail($"{tag}: neighbour {N(neighbour)} does not exist");
                else
                {
                    declaredEdges.Add((province.Id, neighbour));
                    if (!world.Provinces[neighbour - 1].Neighbours.Contains(province.Id)) Fail($"{tag}: adjacency to {N(neighbour)} is not symmetric");
                }
                if (neighbour <= previous) Fail($"{tag}: neighbours must be strictly ascending");
                previous = neighbour;
            }

            var seenGoods = new HashSet<int>();
            foreach (DepositInfo deposit in province.Deposits)
            {
                if (deposit.GoodId < 1 || deposit.GoodId > world.Goods.Length || !world.Goods[deposit.GoodId - 1].IsRaw) Fail($"{tag}: deposit of invalid good {N(deposit.GoodId)}");
                if (!seenGoods.Add(deposit.GoodId)) Fail($"{tag}: duplicate deposit of good {N(deposit.GoodId)}");
                if (deposit.Richness < 1 || deposit.Richness > WorldGenerator.MaxRichness) Fail($"{tag}: deposit richness {N(deposit.Richness)} out of range");
            }
        }

        foreach ((int a, int b) in derivedAdjacency)
        {
            if (!declaredEdges.Contains((a, b)) || !declaredEdges.Contains((b, a))) Fail($"adjacency between {N(a)} and {N(b)} is missing from the province data");
        }
        foreach ((int a, int b) in declaredEdges)
        {
            if (!derivedAdjacency.Contains((a, b)) && !derivedAdjacency.Contains((b, a))) Fail($"adjacency between {N(a)} and {N(b)} has no shared border on the map");
        }

        for (int country = 1; country <= countryCount; country++)
        {
            if (countryProvinces[country] == 0) Fail($"country {N(country)}: owns no province");
            else if (!IsConnected(world, p => world.Provinces[p - 1].Owner == country)) Fail($"country {N(country)}: provinces are not contiguous");
            bool food = false;
            foreach (ProvinceInfo province in world.Provinces)
            {
                if (province.Owner != country) continue;
                foreach (DepositInfo deposit in province.Deposits) food |= deposit.GoodId is Goods.Grain or Goods.Fish;
            }
            if (!food) Fail($"country {N(country)}: has no food deposit");
            if (!guaranteedDeposits.IsDefault)
            {
                foreach (int good in guaranteedDeposits)
                {
                    bool has = false;
                    foreach (ProvinceInfo province in world.Provinces)
                    {
                        if (province.Owner != country) continue;
                        foreach (DepositInfo deposit in province.Deposits) has |= deposit.GoodId == good;
                    }
                    if (!has) Fail($"country {N(country)}: has no deposit of guaranteed good {N(good)}");
                }
            }
        }
        if (!IsConnected(world, _ => true)) Fail("world: province graph is not connected");

        var settlementProvinces = new HashSet<int>();
        for (int i = 0; i < world.Settlements.Length; i++)
        {
            SettlementInfo settlement = world.Settlements[i];
            string tag = "settlement " + N(settlement.Id);
            if (settlement.Id != i + 1) Fail($"{tag}: ids must be sequential from 1");
            if (settlement.Province < 1 || settlement.Province > provinceCount)
            {
                Fail($"{tag}: province {N(settlement.Province)} does not exist");
                continue;
            }
            if (!settlementProvinces.Add(settlement.Province)) Fail($"{tag}: province {N(settlement.Province)} already has a settlement");
            if (!world.Provinces[settlement.Province - 1].Settlements.Contains(settlement.Id)) Fail($"{tag}: province does not list it");
            if (settlement.Population < 1) Fail($"{tag}: population must be positive");
            if (settlement.X < 0 || settlement.X >= map.Width || settlement.Y < 0 || settlement.Y >= map.Height || map.CellProvince[settlement.Y * map.Width + settlement.X] != settlement.Province)
            {
                Fail($"{tag}: position is outside its province");
            }
        }
        foreach (ProvinceInfo province in world.Provinces)
        {
            int population = 0;
            foreach (int id in province.Settlements)
            {
                if (id < 1 || id > world.Settlements.Length || world.Settlements[id - 1].Province != province.Id) Fail($"province {N(province.Id)}: lists settlement {N(id)} that is not in it");
                else population += world.Settlements[id - 1].Population;
            }
            if (province.Population != population) Fail($"province {N(province.Id)}: population does not equal the sum of its settlements");
        }

        return errors.ToImmutableArray();
    }

    private static bool CellsAreConnected(WorldMap map, int province)
    {
        int total = 0;
        int start = -1;
        for (int c = 0; c < map.CellProvince.Length; c++)
        {
            if (map.CellProvince[c] != province) continue;
            total++;
            if (start < 0) start = c;
        }

        var seen = new bool[map.CellProvince.Length];
        var stack = new Stack<int>();
        stack.Push(start);
        seen[start] = true;
        int reached = 0;
        while (stack.Count > 0)
        {
            int cell = stack.Pop();
            reached++;
            int x = cell % map.Width;
            int y = cell / map.Width;
            if (x > 0) Visit(cell - 1);
            if (x + 1 < map.Width) Visit(cell + 1);
            if (y > 0) Visit(cell - map.Width);
            if (y + 1 < map.Height) Visit(cell + map.Width);
        }
        return reached == total;

        void Visit(int next)
        {
            if (seen[next] || map.CellProvince[next] != province) return;
            seen[next] = true;
            stack.Push(next);
        }
    }

    private static void AddEdge(HashSet<(int, int)> edges, int a, int b)
    {
        if (a == b) return;
        edges.Add(a < b ? (a, b) : (b, a));
    }

    private static bool IsConnected(WorldInfo world, System.Func<int, bool> include)
    {
        int start = 0;
        int total = 0;
        for (int p = 1; p <= world.Provinces.Length; p++)
        {
            if (!include(p)) continue;
            total++;
            if (start == 0) start = p;
        }
        if (total == 0) return true;

        var seen = new bool[world.Provinces.Length + 1];
        var stack = new Stack<int>();
        stack.Push(start);
        seen[start] = true;
        int reached = 0;
        while (stack.Count > 0)
        {
            int current = stack.Pop();
            reached++;
            foreach (int next in world.Provinces[current - 1].Neighbours)
            {
                if (next < 1 || next > world.Provinces.Length || seen[next] || !include(next)) continue;
                seen[next] = true;
                stack.Push(next);
            }
        }
        return reached == total;
    }
}
