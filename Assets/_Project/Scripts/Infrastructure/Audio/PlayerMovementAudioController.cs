using MagicWorld.Networking;
using UnityEngine;

namespace MagicWorld.Infrastructure.Audio
{
    /// <summary>
    /// Controlador dedicado de Áudio de Movimentação do Jogador (sincronizado para local e adversários):
    /// 1. footstepClips[]: passos cadenciados pela velocidade horizontal no chão com variação de pitch.
    /// 2. dashClip: disparado instantaneamente no Dash (Shift) ou magias DashMovement.
    /// 3. flightLoopClip: AudioSource dedicado em loop com fade-in/out suave e modulação de pitch pela velocidade de voo.
    /// </summary>
    public sealed class PlayerMovementAudioController : MonoBehaviour
    {
        [Header("Passos (Footsteps)")]
        [SerializeField] private AudioClip[] footstepClips;
        [SerializeField] private float stepDistanceInterval = 2.15f;
        [SerializeField] [Range(0f, 1f)] private float footstepVolume = 0.42f;
        [SerializeField] private float footstepMinPitch = 0.90f;
        [SerializeField] private float footstepMaxPitch = 1.12f;

        [Header("Dash")]
        [SerializeField] private AudioClip dashClip;
        [SerializeField] [Range(0f, 1f)] private float dashVolume = 0.78f;

        [Header("Voo / Levitação (Loop)")]
        [SerializeField] private AudioClip flightLoopClip;
        [SerializeField] [Range(0f, 1f)] private float flightMaxVolume = 0.46f;
        [SerializeField] private float flightFadeSpeed = 4.5f;
        [SerializeField] private float flightBasePitch = 0.92f;
        [SerializeField] private float flightMaxPitch = 1.24f;

        private NetworkMagePlayer _mage;
        private CharacterController _cc;
        private AudioSource _flightLoopSource;

        private Vector3 _lastPos;
        private float _stepAccumDist;
        private int _lastFootstepIndex = -1;
        private bool _wasDashing;

        public void ConfigureClips(AudioClip[] footsteps, AudioClip dash, AudioClip flightLoop)
        {
            if (footsteps != null && footsteps.Length > 0) footstepClips = footsteps;
            if (dash != null) dashClip = dash;
            if (flightLoop != null)
            {
                flightLoopClip = flightLoop;
                if (_flightLoopSource != null) _flightLoopSource.clip = flightLoopClip;
            }
        }

        private void Awake()
        {
            _mage = GetComponent<NetworkMagePlayer>();
            _cc = GetComponent<CharacterController>();
            _lastPos = transform.position;
            AutoLoadFallbackClips();
            EnsureFlightLoopSource();
        }

        private void AutoLoadFallbackClips()
        {
            if (footstepClips == null || footstepClips.Length == 0)
            {
                AudioClip[] loaded = Resources.LoadAll<AudioClip>("Audio/Footsteps");
                if (loaded != null && loaded.Length > 0) footstepClips = loaded;
            }
            if (dashClip == null)
                dashClip = Resources.Load<AudioClip>("Audio/Player_Dash");
            if (flightLoopClip == null)
                flightLoopClip = Resources.Load<AudioClip>("Audio/Player_Flight_Loop");
        }

        private void EnsureFlightLoopSource()
        {
            if (_flightLoopSource != null) return;
            GameObject go = new GameObject("FlightLoopAudioSource");
            go.transform.SetParent(transform, false);
            _flightLoopSource = go.AddComponent<AudioSource>();
            _flightLoopSource.clip = flightLoopClip;
            _flightLoopSource.loop = true;
            _flightLoopSource.playOnAwake = false;
            _flightLoopSource.volume = 0f;
            _flightLoopSource.spatialBlend = 1f;
            _flightLoopSource.rolloffMode = AudioRolloffMode.Logarithmic;
            _flightLoopSource.minDistance = 3f;
            _flightLoopSource.maxDistance = 30f;
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0.0001f) return;

            Vector3 pos = transform.position;
            Vector3 delta = pos - _lastPos;
            _lastPos = pos;

            Vector3 horizDelta = new Vector3(delta.x, 0f, delta.z);
            float horizDist = horizDelta.magnitude;
            float horizSpeed = horizDist / dt;
            float totalSpeed = delta.magnitude / dt;

            bool isFlying = _mage != null && _mage.IsFlyingActive;
            bool isDashing = _mage != null && _mage.IsDashingActive;
            bool isGrounded = !isFlying && (_cc != null ? _cc.isGrounded : Mathf.Abs(delta.y / dt) < 0.5f);

            // 1. Dash instantâneo (local e sincronizado para oponentes via estado Networked)
            if (isDashing && !_wasDashing)
            {
                PlayDashSound();
            }
            _wasDashing = isDashing;

            // 2. Passos sincronizados com velocidade horizontal no chão
            if (isGrounded && !isDashing && horizSpeed > 0.65f)
            {
                _stepAccumDist += horizDist;
                if (_stepAccumDist >= stepDistanceInterval)
                {
                    _stepAccumDist -= stepDistanceInterval;
                    PlayRandomFootstep();
                }
            }
            else if (!isGrounded)
            {
                _stepAccumDist = stepDistanceInterval * 0.5f; // Toca passo firme logo ao pousar
            }

            // 3. Loop contínuo de Voo com fade-in/out suave e modulação de pitch pela velocidade
            UpdateFlightLoop(isFlying, totalSpeed, dt);
        }

        public void PlayDashSound()
        {
            if (dashClip == null) return;
            AudioPoolService.EnsureInstance().Play3D(dashClip, transform.position + Vector3.up * 0.8f, dashVolume, 0.94f, 1.08f);
        }

        private void PlayRandomFootstep()
        {
            if (footstepClips == null || footstepClips.Length == 0) return;
            int idx = Random.Range(0, footstepClips.Length);
            if (footstepClips.Length > 1 && idx == _lastFootstepIndex)
                idx = (idx + 1) % footstepClips.Length;
            _lastFootstepIndex = idx;

            AudioClip clip = footstepClips[idx];
            if (clip != null)
            {
                AudioPoolService.EnsureInstance().Play3D(clip, transform.position, footstepVolume, footstepMinPitch, footstepMaxPitch, 2f, 22f);
            }
        }

        private void UpdateFlightLoop(bool isFlying, float speed, float dt)
        {
            if (_flightLoopSource == null || flightLoopClip == null) return;
            if (_flightLoopSource.clip != flightLoopClip) _flightLoopSource.clip = flightLoopClip;

            float targetVol = isFlying ? flightMaxVolume : 0f;
            if (isFlying && !_flightLoopSource.isPlaying)
                _flightLoopSource.Play();

            _flightLoopSource.volume = Mathf.MoveTowards(_flightLoopSource.volume, targetVol, flightFadeSpeed * dt);

            float speedNorm = Mathf.Clamp01(speed / 16f);
            float targetPitch = Mathf.Lerp(flightBasePitch, flightMaxPitch, speedNorm);
            _flightLoopSource.pitch = Mathf.Lerp(_flightLoopSource.pitch, targetPitch, Mathf.Clamp01(dt * 6f));

            if (!isFlying && _flightLoopSource.volume <= 0.005f && _flightLoopSource.isPlaying)
                _flightLoopSource.Stop();
        }
    }
}
