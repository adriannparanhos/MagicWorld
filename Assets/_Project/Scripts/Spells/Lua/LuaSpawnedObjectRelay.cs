using System;
using MagicWorld.Core;
using UnityEngine;

namespace MagicWorld.Spells.Lua
{
    public sealed class LuaSpawnedObjectRelay : MonoBehaviour
    {
        private int _objectId;
        private CombatantIdentity _ownerIdentity;
        private Action<int, Vector3, string> _onHitCallback;
        private float _lastHitTime = -1f;

        public void Initialize(int objectId, CombatantIdentity ownerIdentity, Action<int, Vector3, string> onHitCallback)
        {
            _objectId = objectId;
            _ownerIdentity = ownerIdentity;
            _onHitCallback = onHitCallback;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (other == null || other.isTrigger) return;
            HandleImpact(other, other.ClosestPoint(transform.position));
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (collision == null || collision.collider == null) return;
            Vector3 hitPoint = collision.contactCount > 0 ? collision.GetContact(0).point : transform.position;
            HandleImpact(collision.collider, hitPoint);
        }

        private void HandleImpact(Collider other, Vector3 hitPoint)
        {
            if (_onHitCallback == null) return;
            if (Time.time - _lastHitTime < 0.05f) return;

            if (_ownerIdentity != null &&
                (other.gameObject == _ownerIdentity.gameObject || other.transform.IsChildOf(_ownerIdentity.transform)))
            {
                return;
            }

            // Ignore collisions with other objects spawned by the same spell
            if (other.GetComponent<LuaSpawnedObjectRelay>() != null)
            {
                return;
            }

            string targetId = null;
            CombatantIdentity hitIdentity = other.GetComponentInParent<CombatantIdentity>();
            if (hitIdentity != null)
            {
                TeamId ownerTeam = _ownerIdentity != null ? _ownerIdentity.TeamId : TeamId.None;
                if (ownerTeam != TeamId.None && hitIdentity.TeamId == ownerTeam)
                {
                    return; // Friendly fire protection
                }

                targetId = hitIdentity.PlayerId;
            }

            _lastHitTime = Time.time;
            _onHitCallback.Invoke(_objectId, hitPoint, targetId);
        }
    }
}
