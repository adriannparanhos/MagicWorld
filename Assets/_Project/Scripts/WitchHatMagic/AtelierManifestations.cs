using MagicWorld.ArcaneLanguage;
using MagicWorld.Audio;
using MagicWorld.Combat;
using MagicWorld.Core;
using MagicWorld.Player;
using MagicWorld.Spells.Lua;
using MagicWorld.VoxelWorld;
using UnityEngine;

namespace MagicWorld.WitchHatMagic
{
    /// <summary>
    /// Controla o jato/mangueira contínua saindo do cajado em tempo real durante duration,
    /// acompanhando a mira do Player, empurrando e causando dano contínuo.
    /// </summary>
    public sealed class AtelierContinuousStreamController : MonoBehaviour
    {
        private CombatantIdentity _owner;
        private Camera _aimCamera;
        private Transform _staffOrigin;
        private CompiledAtelierSpell _compiled;
        private LineRenderer _lr;
        private Material _mat;
        private AudioClip _impactClip;
        private float _remaining;
        private float _tickTimer;
        private float _maxRange;
        private GameObject _impactVfx;

        public void Initialize(
            CombatantIdentity owner,
            Transform staffOrigin,
            CompiledAtelierSpell compiled,
            Material baseMat,
            AudioClip impactClip)
        {
            _owner = owner;
            _staffOrigin = staffOrigin;
            _aimCamera = owner != null ? owner.GetComponentInChildren<Camera>() : null;
            _compiled = compiled;
            _mat = baseMat;
            _impactClip = impactClip;
            _remaining = Mathf.Clamp(compiled.duration, 1.2f, 8.0f);
            _maxRange = Mathf.Clamp(18f * compiled.sizePowerMultiplier, 12f, 32f);

            _lr = gameObject.AddComponent<LineRenderer>();
            _lr.positionCount = 2;
            _lr.startWidth = Mathf.Clamp(0.28f * compiled.scale, 0.14f, 0.75f);
            _lr.endWidth = _lr.startWidth * 1.45f;
            _lr.material = new Material(Shader.Find("Sprites/Default"));
            _lr.startColor = compiled.PrimaryColor;
            _lr.endColor = compiled.SecondaryColor;

            _impactVfx = new GameObject("StreamTipVfx");
            _impactVfx.transform.SetParent(transform, false);
            ProceduralShapeFactory.AttachProceduralVfx(_impactVfx, "sparks", compiled.PrimaryColor);
        }

        private void Update()
        {
            _remaining -= Time.deltaTime;
            if (_remaining <= 0f || _owner == null)
            {
                Destroy(gameObject);
                return;
            }

            Vector3 origin = _staffOrigin != null ? _staffOrigin.position : _owner.transform.position + Vector3.up * 1.4f;
            Vector3 dir = _aimCamera != null ? _aimCamera.transform.forward : _owner.transform.forward;

            Vector3 endPoint = origin + dir * _maxRange;
            CombatantIdentity hitEnemy = null;

            RaycastHit[] hits = Physics.SphereCastAll(origin, 0.4f, dir, _maxRange, ~0, QueryTriggerInteraction.Ignore);
            float closest = _maxRange;
            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i].collider == null || hits[i].collider.transform.IsChildOf(_owner.transform)) continue;
                if (hits[i].distance < closest)
                {
                    closest = hits[i].distance;
                    endPoint = hits[i].point;
                    hitEnemy = hits[i].collider.GetComponentInParent<CombatantIdentity>();
                }
            }

            _lr.SetPosition(0, origin);
            _lr.SetPosition(1, endPoint);
            if (_impactVfx != null) _impactVfx.transform.position = endPoint;

            _tickTimer += Time.deltaTime;
            if (_tickTimer >= 0.16f)
            {
                _tickTimer = 0f;
                if (hitEnemy != null && ArcaneCombatUtils.IsEnemy(_owner, hitEnemy))
                {
                    ArcaneCombatUtils.Damage(hitEnemy, Mathf.Max(2f, _compiled.damage * 0.24f), endPoint, _owner, "ContinuousStream");
                    PhysicsImpulseReceiver imp = hitEnemy.GetComponent<PhysicsImpulseReceiver>();
                    if (imp != null) imp.AddImpulse(dir * Mathf.Max(6f, Mathf.Abs(_compiled.impulseForce) * 0.55f));
                }
                else if (closest < _maxRange - 0.1f && VoxelWorldManager.Instance != null)
                {
                    VoxelWorldManager.Instance.ExplodeRadius(endPoint, 1.35f, 0.22f);
                }
            }
        }
    }

    /// <summary>
    /// Teto Elemental suspenso a ~5m acima do aimPoint que chove dano/efeitos continuamente em quem está embaixo.
    /// </summary>
    public sealed class AtelierCeilingController : MonoBehaviour
    {
        private CombatantIdentity _owner;
        private CompiledAtelierSpell _compiled;
        private Material _mat;
        private AudioClip _impactClip;
        private float _remaining;
        private float _tickTimer;

        public void Initialize(CombatantIdentity owner, CompiledAtelierSpell compiled, Material baseMat, AudioClip impactClip)
        {
            _owner = owner;
            _compiled = compiled;
            _mat = baseMat;
            _impactClip = impactClip;
            _remaining = Mathf.Clamp(compiled.duration, 2f, 9f);
        }

        private void Update()
        {
            _remaining -= Time.deltaTime;
            if (_remaining <= 0f)
            {
                Destroy(gameObject);
                return;
            }

            _tickTimer += Time.deltaTime;
            if (_tickTimer < 0.35f) return;
            _tickTimer = 0f;

            float radius = Mathf.Max(2.5f, _compiled.areaRadius);
            Vector3 groundCenter = new Vector3(transform.position.x, Mathf.Max(0.2f, transform.position.y - 5f), transform.position.z);

            // Raio visual de chuva elemental caindo do teto
            Vector2 rnd = Random.insideUnitCircle * (radius * 0.75f);
            Vector3 dropPos = groundCenter + new Vector3(rnd.x, 0.25f, rnd.y);
            ArcaneCombatUtils.SpawnBurst(dropPos, 1.1f, _compiled.PrimaryColor, _mat);
            if (VoxelWorldManager.Instance != null)
                VoxelWorldManager.Instance.ExplodeRadius(dropPos, 1.6f, 0.22f);

            CombatantIdentity[] all = FindObjectsByType<CombatantIdentity>();
            for (int i = 0; i < all.Length; i++)
            {
                CombatantIdentity t = all[i];
                if (!ArcaneCombatUtils.IsEnemy(_owner, t)) continue;
                Vector2 flatDiff = new Vector2(t.transform.position.x - groundCenter.x, t.transform.position.z - groundCenter.z);
                if (flatDiff.magnitude <= radius && t.transform.position.y <= transform.position.y + 0.5f)
                {
                    ArcaneCombatUtils.Damage(t, Mathf.Max(3f, _compiled.damage * 0.26f), t.transform.position + Vector3.up, _owner, "ElementalCeiling");
                    if (_compiled.HasWhileActive("CrushDown"))
                    {
                        PhysicsImpulseReceiver imp = t.GetComponent<PhysicsImpulseReceiver>();
                        if (imp != null) imp.AddImpulse(Vector3.down * 8f);
                    }
                }
            }
        }
    }

    /// <summary>
    /// Erupção Terrestre: brota rapidamente do chão subindo e desaparece ao fim da duração.
    /// </summary>
    public sealed class AtelierEruptionController : MonoBehaviour
    {
        private Vector3 _targetPos;
        private float _riseSpeed = 24f;

        public void Initialize(Vector3 targetPos, float lifetime)
        {
            _targetPos = targetPos;
            Destroy(gameObject, Mathf.Clamp(lifetime, 1.5f, 6f));
        }

        private void Update()
        {
            transform.position = Vector3.MoveTowards(transform.position, _targetPos, _riseSpeed * Time.deltaTime);
        }
    }

    /// <summary>
    /// Trava o movimento e ataques de um alvo congelado dentro de um FreezeBlock durante duration.
    /// </summary>
    public sealed class AtelierFreezeEffect : MonoBehaviour
    {
        private float _remaining;
        private FirstPersonController _fpc;
        private DummySimpleAttack _dummyAtk;
        private bool _fpcWasEnabled;
        private bool _dummyWasEnabled;

        public void Apply(float duration)
        {
            if (_remaining <= 0f)
            {
                _fpc = GetComponent<FirstPersonController>();
                if (_fpc != null) { _fpcWasEnabled = _fpc.enabled; _fpc.enabled = false; }

                _dummyAtk = GetComponent<DummySimpleAttack>();
                if (_dummyAtk != null) { _dummyWasEnabled = _dummyAtk.enabled; _dummyAtk.enabled = false; }
            }
            _remaining = Mathf.Max(_remaining, Mathf.Clamp(duration, 1f, 6f));
        }

        private void Update()
        {
            _remaining -= Time.deltaTime;
            if (_remaining <= 0f)
            {
                Restore();
                Destroy(this);
            }
        }

        private void OnDestroy() => Restore();

        private void Restore()
        {
            if (_fpc != null) { _fpc.enabled = _fpcWasEnabled; _fpc = null; }
            if (_dummyAtk != null) { _dummyAtk.enabled = _dummyWasEnabled; _dummyAtk = null; }
        }
    }

    /// <summary>
    /// Bumerangue Instável: lança a massa elemental para frente e após ~0.8s inverte o curso
    /// voltando em alta velocidade contra o próprio conjurador (causando dano e recuo se atingir!).
    /// </summary>
    public sealed class AtelierBoomerangController : MonoBehaviour
    {
        private CombatantIdentity _owner;
        private CompiledAtelierSpell _compiled;
        private Material _mat;
        private AudioClip _explosionClip;
        private Rigidbody _rb;
        private float _elapsed;
        private bool _returning;
        private bool _hit;
        private float _speed;

        public void Initialize(
            CombatantIdentity owner,
            CompiledAtelierSpell compiled,
            Vector3 initialDir,
            Material mat,
            AudioClip explosionClip)
        {
            _owner = owner;
            _compiled = compiled;
            _mat = mat;
            _explosionClip = explosionClip;
            _speed = Mathf.Clamp(compiled.speed > 5f ? compiled.speed : 20f, 14f, 30f);

            _rb = GetComponent<Rigidbody>();
            if (_rb != null)
            {
                _rb.useGravity = false;
                _rb.linearVelocity = initialDir.normalized * _speed;
            }

            Destroy(gameObject, Mathf.Clamp(compiled.duration, 2.5f, 6f));
        }

        private void FixedUpdate()
        {
            if (_hit || _rb == null) return;
            _elapsed += Time.fixedDeltaTime;

            if (!_returning && _elapsed >= 0.8f)
            {
                _returning = true;
            }

            if (_returning && _owner != null)
            {
                Vector3 targetPos = _owner.transform.position + Vector3.up * 1.1f;
                Vector3 toOwner = (targetPos - transform.position).normalized;
                _rb.linearVelocity = Vector3.Lerp(_rb.linearVelocity, toOwner * (_speed * 1.35f), Time.fixedDeltaTime * 7f);

                // Detecção direta de impacto no próprio conjurador!
                if (Vector3.Distance(transform.position, targetPos) <= 1.15f)
                {
                    TriggerSelfHit(targetPos);
                }
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (_hit || other == null || other.isTrigger) return;

            if (_owner != null && (other.gameObject == _owner.gameObject || other.transform.IsChildOf(_owner.transform)))
            {
                if (_returning) TriggerSelfHit(transform.position);
                return;
            }

            CombatantIdentity target = other.GetComponentInParent<CombatantIdentity>();
            if (target != null && ArcaneCombatUtils.IsEnemy(_owner, target))
            {
                ArcaneCombatUtils.Damage(target, _compiled.damage * 0.7f, transform.position, _owner, "BoomerangUnstable");
                ArcaneCombatUtils.SpawnBurst(transform.position, 2.5f, _compiled.PrimaryColor, _mat);
                VoxelWorldManager.Instance?.ExplodeRadius(transform.position, 2.6f, 0.35f);
                AudioController.PlayClip3D(_explosionClip, transform.position, 0.9f);
                _hit = true;
                Destroy(gameObject);
            }
            else if (!_returning)
            {
                VoxelWorldManager.Instance?.ExplodeRadius(transform.position, 2.2f, 0.30f);
                // Rebate na parede e volta imediatamente pro conjurador!
                _returning = true;
            }
        }

        private void TriggerSelfHit(Vector3 pos)
        {
            _hit = true;
            float dmg = Mathf.Clamp(_compiled.selfDamageOnCast > 1f ? _compiled.selfDamageOnCast : _compiled.damage * 0.6f, 8f, 28f);
            if (_owner != null)
            {
                ArcaneCombatUtils.Damage(_owner, dmg, pos, _owner, "BoomerangBackfire");
                PhysicsImpulseReceiver imp = _owner.GetComponent<PhysicsImpulseReceiver>();
                if (imp != null)
                {
                    Vector3 knock = _rb != null && _rb.linearVelocity.sqrMagnitude > 0.1f
                        ? _rb.linearVelocity.normalized * 14f + Vector3.up * 5f
                        : Vector3.up * 8f;
                    imp.AddImpulse(knock);
                }
            }

            ArcaneCombatUtils.SpawnBurst(pos, 3.0f, _compiled.PrimaryColor, _mat);
            VoxelWorldManager.Instance?.ExplodeRadius(pos, 2.8f, 0.35f);
            AudioController.PlayClip3D(_explosionClip, pos, 1f);
            Debug.Log("[BoomerangUnstable] Magia instável retornou e atingiu o próprio conjurador!");
            Destroy(gameObject);
        }
    }
}
