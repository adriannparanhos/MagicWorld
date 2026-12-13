using MagicWorld.Profile;

namespace MagicWorld.Profile
{
    /// <summary>
    /// Estado de sessão exclusivamente em memória para a instância local do jogador.
    /// Populado no MainMenu ao clicar em Criar/Entrar/Salvar Mago; a SampleScene e o NetworkMagePlayer
    /// NUNCA releem PlayerPrefs no Spawned() — leem apenas esta classe isolada por processo!
    /// </summary>
    public static class LocalPlayerProfile
    {
        private static MageProfileData _sessionProfile;

        public static MageProfileData Current
        {
            get
            {
                if (_sessionProfile == null)
                {
                    // Fallback seguro apenas se a SampleScene for executada diretamente no Editor sem passar pelo MainMenu
                    _sessionProfile = MageProfileRepository.Load().Clone();
                    _sessionProfile.Sanitize();
                }
                return _sessionProfile;
            }
        }

        public static string PlayerName
        {
            get => Current.mageName;
            set
            {
                MageProfileData p = Current;
                p.mageName = string.IsNullOrWhiteSpace(value) ? "Mago" : value.Trim();
                p.Sanitize();
            }
        }

        public static void SetFromMenu(MageProfileData profile)
        {
            _sessionProfile = profile != null ? profile.Clone() : new MageProfileData();
            _sessionProfile.Sanitize();
        }
    }
}
