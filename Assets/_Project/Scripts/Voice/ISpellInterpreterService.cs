using System.Threading.Tasks;

namespace MagicWorld.Voice
{
    public interface ISpellInterpreterService
    {
        Task<SpellResolutionResult> ResolveFromAudioAsync(byte[] wavData);
        Task<SpellResolutionResult> ResolveFromTextAsync(string phrase);
    }
}
