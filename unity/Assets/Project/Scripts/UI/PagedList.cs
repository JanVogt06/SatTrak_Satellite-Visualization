using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

public struct ListRow
{
    public string Title;
    public string Detail;
    public string Badge;
    public Color BadgeColor;
}

public class PagedList<T>
{
    private const int PageSize = 20;

    private readonly RectTransform _content;
    private readonly ScrollRect _scroll;
    private readonly GameObject _rowPrefab;
    private readonly Button _first;
    private readonly Button _previous;
    private readonly Button _next;
    private readonly Button _last;
    private readonly TMP_Text _pageLabel;
    private readonly TMP_Text _countLabel;
    private readonly Func<T, ListRow> _describe;
    private readonly Action<T> _select;

    private IReadOnlyList<T> _items = Array.Empty<T>();
    private int _page;

    private int LastPage => Mathf.Max(0, (_items.Count - 1) / PageSize);

    public PagedList(RectTransform content, GameObject rowPrefab, Button first, Button previous, Button next, Button last,
        TMP_Text pageLabel, TMP_Text countLabel, Func<T, ListRow> describe, Action<T> select)
    {
        _content = content;
        _scroll = content.GetComponentInParent<ScrollRect>(true);
        _rowPrefab = rowPrefab;
        _first = first;
        _previous = previous;
        _next = next;
        _last = last;
        _pageLabel = pageLabel;
        _countLabel = countLabel;
        _describe = describe;
        _select = select;

        _first.onClick.AddListener(() => Turn(0));
        _previous.onClick.AddListener(() => Turn(_page - 1));
        _next.onClick.AddListener(() => Turn(_page + 1));
        _last.onClick.AddListener(() => Turn(LastPage));
    }

    public void Show(IReadOnlyList<T> items)
    {
        _items = items;
        ShowPage(0);
    }

    public void Refresh() => ShowPage(_page);

    private void Turn(int page)
    {
        EventSystem.current.SetSelectedGameObject(null);
        ShowPage(page);
    }

    private void ShowPage(int page)
    {
        _page = Mathf.Clamp(page, 0, LastPage);
        _first.interactable = _previous.interactable = _page > 0;
        _next.interactable = _last.interactable = _page < LastPage;
        _countLabel.text = _items.Count.ToString();
        _pageLabel.text = _items.Count == 0 ? GameText.Get("NoResults") : GameText.Get("PageLabel", _page + 1, LastPage + 1);

        foreach (Transform row in _content)
        {
            row.gameObject.SetActive(false);
            Object.Destroy(row.gameObject);
        }

        int end = Mathf.Min((_page + 1) * PageSize, _items.Count);
        for (int i = _page * PageSize; i < end; i++)
        {
            T item = _items[i];
            var row = Object.Instantiate(_rowPrefab, _content);
            var description = _describe(item);
            var texts = row.GetComponentsInChildren<TextMeshProUGUI>(true);
            texts[0].text = description.Title;
            texts[1].text = description.Detail;
            texts[2].text = description.Badge;
            texts[2].color = description.BadgeColor;
            row.GetComponent<Button>().onClick.AddListener(() => _select(item));
        }

        LayoutRebuilder.ForceRebuildLayoutImmediate(_content);
        _scroll.verticalNormalizedPosition = 1f;
    }
}
