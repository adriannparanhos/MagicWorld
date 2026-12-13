using MagicWorld.Core;
using UnityEngine;

namespace MagicWorld.Combat
{
    public sealed class SpellCaster : MonoBehaviour
    {
        [Header("Input & Authority")]
        [SerializeField] private MonoBehaviour inputSource;
        [SerializeField] private MonoBehaviour spellAuthoritySource;

        [Header("Aiming")]
        [SerializeField] private Camera aimCamera;
        [SerializeField] private Transform spellSpawnPoint;
        [SerializeField] private float maxAimDistance = 120f;
        [SerializeField] private LayerMask aimLayerMask = ~0;

        private IPlayerInput _input;
        private ISpellCastAuthority _authority;

        public void SetSpellSpawnPoint(Transform newSpawn) => spellSpawnPoint = newSpawn;

        private void Awake()
        {
            _input = inputSource as IPlayerInput ?? GetComponent<IPlayerInput>();
            _authority = spellAuthoritySource as ISpellCastAuthority ?? GetComponent<ISpellCastAuthority>();

            if (aimCamera == null)
            {
                aimCamera = GetComponentInChildren<Camera>();
            }
        }

        private void OnEnable()
        {
            if (_input != null)
            {
                _input.OnPrimaryCastPressed += HandlePrimaryCast;
                _input.OnSecondaryCastPressed += HandleSecondaryCast;
            }
        }

        private void OnDisable()
        {
            if (_input != null)
            {
                _input.OnPrimaryCastPressed -= HandlePrimaryCast;
                _input.OnSecondaryCastPressed -= HandleSecondaryCast;
            }
        }

        private void HandlePrimaryCast() => SendCastRequest(0);
        private void HandleSecondaryCast() => SendCastRequest(1);

        public bool SendCastRequest(int slotIndex)
        {
            if (_authority == null || aimCamera == null || spellSpawnPoint == null)
            {
                return false;
            }

            Vector3 targetPoint = ResolveAimPoint();
            Vector3 origin = spellSpawnPoint.position;
            Vector3 direction = (targetPoint - origin).normalized;

            SpellCastRequest request = new SpellCastRequest(
                slotIndex,
                origin,
                direction,
                Time.timeAsDouble);

            return _authority.RequestCast(request);
        }

        private Vector3 ResolveAimPoint()
        {
            Ray centerRay = aimCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            RaycastHit[] hits = Physics.RaycastAll(centerRay, maxAimDistance, aimLayerMask, QueryTriggerInteraction.Ignore);

            float closestDistance = maxAimDistance;
            Vector3 bestPoint = centerRay.GetPoint(maxAimDistance);

            for (int i = 0; i < hits.Length; i++)
            {
                Collider hitCollider = hits[i].collider;
                if (hitCollider == null || hitCollider.transform.IsChildOf(transform))
                {
                    continue;
                }

                if (hits[i].distance < closestDistance)
                {
                    closestDistance = hits[i].distance;
                    bestPoint = hits[i].point;
                }
            }

            return bestPoint;
        }
    }
}
