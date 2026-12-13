using MagicWorld.Combat;
using MagicWorld.Player;
using MagicWorld.Presentation;
using MagicWorld.Voice;
using UnityEngine;

namespace MagicWorld.Profile
{
    /// <summary>
    /// Aplica automaticamente o MageProfileData salvo (mage_profile.json ou MatchSessionBridge)
    /// e as configurações (volume / sensibilidade do mouse) ao Player ao carregar a SampleScene —
    /// funcionando tanto vindo do Lobby quanto iniciando a SampleScene direto no Editor.
    /// </summary>
    public sealed class PlayerProfileApplier : MonoBehaviour
    {
        private void Start()
        {
            GameSettingsService.ApplyAll();

            FirstPersonCamera fpsCam = GetComponent<FirstPersonCamera>();
            if (fpsCam != null) fpsCam.SetMouseSensitivity(GameSettingsService.MouseSensitivity);

            MageProfileData profile = MageProfileRepository.Load();
            ApplyToPlayer(profile);
        }

        public void ApplyToPlayer(MageProfileData profile)
        {
            if (profile == null) profile = new MageProfileData();
            profile.Sanitize();

            // 1. Atualiza o corpo humanoide em blocos do Player (cabeça oculta em 1ª pessoa)
            BlockyHumanoidBuilder.BuildFromProfile(
                transform,
                "BlockyMageBody",
                profile,
                robeColor: new Color(0.18f, 0.36f, 0.78f),
                accentColor: new Color(0.95f, 0.78f, 0.22f),
                hideHeadForFirstPerson: true,
                includeStaffInHand: false,
                rootOffsetY: -0.9f);

            // 2. Atualiza o cajado em 1ª pessoa conforme staffIndex escolhido (0..4) e reconecta SpellSpawnPoint
            Transform staffPivot = transform.Find("Main Camera/StaffPivot");
            if (staffPivot != null)
            {
                Transform newSpawn = BlockyStaffBuilder.BuildFirstPersonStaff(staffPivot, profile.staffIndex, out _);
                SpellCaster caster = GetComponent<SpellCaster>();
                if (caster != null) caster.SetSpellSpawnPoint(newSpawn);

                VoiceSpellRecorder voice = GetComponent<VoiceSpellRecorder>();
                if (voice != null) voice.SetSpellSpawnPoint(newSpawn);
            }
        }
    }
}
