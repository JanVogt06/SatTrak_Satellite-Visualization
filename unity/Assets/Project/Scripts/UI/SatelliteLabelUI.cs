using Satellites;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(Button))]
public class SatelliteLabelUI : MonoBehaviour
{
    public TextMeshProUGUI labelText;
    public SearchPanelController controller;

    private Satellite _satellite;

    private void Awake() => GetComponent<Button>().onClick.AddListener(OnLabelClicked);

    public void SetTarget(Satellite satellite)
    {
        if (_satellite == satellite) return;
        _satellite = satellite;
        labelText.text = satellite.Label;
        gameObject.SetActive(true);
    }

    public void Hide()
    {
        _satellite = null;
        gameObject.SetActive(false);
    }

    private void OnLabelClicked()
    {
        var satellite = _satellite;
        Hide();
        controller.OnItemSelected(satellite);
    }
}
