using System;
using UnityEngine;
using TMPro;
using UnityEngine.UI;

public class UnitWorldUI : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI movePointsText;
    [SerializeField] private TextMeshProUGUI actionPointsText;
    [SerializeField] private Unit unit;
    [SerializeField] private Image healthBarImage;
    [SerializeField] private HealthSystem healthSystem;

    private void Awake()
    {
        // #7: Eliminar UI flotante sobre las cabezas de los personajes (ahora toda la info vive en el HUD superior derecho)
        gameObject.SetActive(false);
    }
}
