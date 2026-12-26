using Satellites;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class SatelliteShowHide : MonoBehaviour
{
    public Toggle showHide;
    public GameObject satelliteParent;

    public SearchPanelController searchPanelController;

    private void Start()
    {
        showHide.isOn = true;
        satelliteParent.SetActive(true);
    }

    public void ShowHideSatellites()
    {
        bool state = showHide.isOn;

        searchPanelController.openButton.interactable = state;
        if (!state) searchPanelController.ClosePanel();

        satelliteParent.SetActive(state);

        SatelliteManager.Instance.satellitesActive = state;
    }

}
