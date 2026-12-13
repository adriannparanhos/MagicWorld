using MagicWorld.Spells.Sculpture;

namespace MagicWorld.Spells.Cache
{
    public interface ISpellCacheRepository
    {
        bool TryGet(string normalizedPhrase, out SculptedSpellBlueprint blueprint);
        void Save(string normalizedPhrase, SculptedSpellBlueprint blueprint);
    }
}
