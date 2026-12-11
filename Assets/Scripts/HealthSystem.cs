using System;
using System.Collections.Generic;
using UnityEngine;

public class HealthSystem : MonoBehaviour
{
    public event EventHandler OnDamaged;
    public event EventHandler OnMoodDepleted;
    public event EventHandler OnMoodMaximized;

    [Header("Configuracion Base")]
    [SerializeField] private int maxHealth = 100;
    private int health;

    private List<RuntimeGesture> runtimeGestures = new List<RuntimeGesture>();

    private void Awake()
    {
        health = maxHealth / 2;
    }

    public void SetupFromEmotype(EmotypeData emotypeData)
    {
        runtimeGestures.Clear();

        if (emotypeData == null) return;

        // #20: Usar los nudos esenciales del Emotipo (los transferibles son vida extra para cosmicos en late game)
        int essentialKnots = emotypeData.GetEssencials_Knots();
        maxHealth = essentialKnots > 0 ? essentialKnots : Mathf.Max(1, emotypeData.GetMaxMoodValue());
        // Inicia siempre en el punto medio (50%) entre 0 (Arquetopia) y maxHealth (Materializacion)
        health = maxHealth / 2;

        foreach (GestureData gesture in emotypeData.GetAvailableGestures())
        {
            if (gesture != null)
            {
                runtimeGestures.Add(new RuntimeGesture(gesture));
            }
        }

        OnDamaged?.Invoke(this, EventArgs.Empty);
    }

    public void Release(int damageAmount)
    {
        health -= damageAmount;
        if (health < 0) health = 0;

        OnDamaged?.Invoke(this, EventArgs.Empty);

        if (health == 0)
        {
            OnMoodDepleted?.Invoke(this, EventArgs.Empty);
        }
    }

    public void Restrain(int healAmount)
    {
        health += healAmount;
        if (health > maxHealth) health = maxHealth;

        OnDamaged?.Invoke(this, EventArgs.Empty);

        if (health == maxHealth)
        {
            OnMoodMaximized?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>
    /// Sincroniza el valor de nudos desde/hacia el reflejo toroidal sin disparar doble evento de limite.
    /// </summary>
    public void SyncHealthSilent(int newHealth, int newMaxHealth)
    {
        maxHealth = Mathf.Max(1, newMaxHealth);
        health = Mathf.Clamp(newHealth, 0, maxHealth);
        OnDamaged?.Invoke(this, EventArgs.Empty);
    }

    public void RestoreAllGestureUses()
    {
        foreach (RuntimeGesture gesture in runtimeGestures)
        {
            gesture.ResetUses();
        }
    }

    public int GetHealth() => health;
    public int GetMaxHealth() => maxHealth;
    public float GetHealthNormalized() => maxHealth > 0 ? (float)health / (float)maxHealth : 0f;
    public List<RuntimeGesture> GetRuntimeGestures() => runtimeGestures;
    public bool IsAtBoundary() => health <= 0 || health >= maxHealth;
}
