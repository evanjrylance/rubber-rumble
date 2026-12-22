namespace Brawler
{
    /// <summary>Decides who takes part.</summary>
    public static class CharacterSpawnService
    {
        /// <summary>
        /// Random characters without doubles, `first` in front when given. Repeats only when more than ten are asked for.
        /// </summary>
        public static CharacterId[] PickUnique(int count, CharacterId? first, System.Random random)
        {
            if (random == null) random = new System.Random();
            var pool = new CharacterId[CharacterTable.Count];
            for (int i = 0; i < pool.Length; i++) pool[i] = (CharacterId)i;

            int start = 0;
            if (first.HasValue)
            {
                Swap(pool, 0, (int)first.Value);
                start = 1;
            }
            for (int i = start; i < pool.Length - 1; i++) Swap(pool, i, random.Next(i, pool.Length));

            var picked = new CharacterId[count < 0 ? 0 : count];
            for (int i = 0; i < picked.Length; i++) picked[i] = pool[i % pool.Length];
            return picked;
        }

        static void Swap(CharacterId[] pool, int a, int b)
        {
            CharacterId kept = pool[a];
            pool[a] = pool[b];
            pool[b] = kept;
        }
    }
}
