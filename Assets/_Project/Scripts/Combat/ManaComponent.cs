using System;
using MagicWorld.Core;
using UnityEngine;

namespace MagicWorld.Combat
{
    public sealed class ManaComponent : MonoBehaviour, IManaProvider
    {
        [Header("Mana Settings")]
        [SerializeField] private float maxMana = 100f;
        [SerializeField] private float regenPerSecond = 12f;

        private float _currentMana;

        public float CurrentMana => _currentMana;
        public float MaxMana => maxMana;
        public bool IsNetworkControlled { get; set; }

        public event Action<float, float> OnManaChanged;

        private void Awake()
        {
            _currentMana = Mathf.Max(0f, maxMana);
        }

        private void Start()
        {
            OnManaChanged?.Invoke(_currentMana, maxMana);
        }

        private void Update()
        {
            if (IsNetworkControlled) return;
            if (_currentMana >= maxMana || regenPerSecond <= 0f)
            {
                return;
            }

            _currentMana = Mathf.Min(maxMana, _currentMana + regenPerSecond * Time.deltaTime);
            OnManaChanged?.Invoke(_currentMana, maxMana);
        }

        public bool HasEnoughMana(float amount) => _currentMana >= amount;

        public bool TryConsume(float amount)
        {
            if (amount <= 0f)
            {
                return true;
            }

            if (_currentMana < amount)
            {
                return false;
            }

            _currentMana = Mathf.Max(0f, _currentMana - amount);
            OnManaChanged?.Invoke(_currentMana, maxMana);
            return true;
        }

        public void Restore(float amount)
        {
            if (amount <= 0f) return;
            _currentMana = Mathf.Min(maxMana, _currentMana + amount);
            OnManaChanged?.Invoke(_currentMana, maxMana);
        }

        public void ResetMana()
        {
            _currentMana = Mathf.Max(0f, maxMana);
            OnManaChanged?.Invoke(_currentMana, maxMana);
        }

        public void SyncFromNetwork(float current, float max)
        {
            maxMana = Mathf.Max(1f, max);
            if (!Mathf.Approximately(_currentMana, current))
            {
                _currentMana = Mathf.Clamp(current, 0f, maxMana);
                OnManaChanged?.Invoke(_currentMana, maxMana);
            }
        }
    }
}
