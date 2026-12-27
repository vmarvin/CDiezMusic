using System.Collections;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;

namespace CDiezMusic.Wpf.Controls;

/// <summary>
/// Virtualized scrolling track list with an optional header that scrolls as the first item.
/// Mirrors the original app's ListView-based track lists: only visible rows (plus a small cache)
/// are realized, so opening a 400+ track playlist or My Tracks no longer builds every TrackRow
/// synchronously.
///
/// The rows are an owned ObservableCollection&lt;object&gt; (header + tracks), NOT a
/// CompositeCollection: WPF's CompositeCollectionView can throw ArgumentOutOfRangeException from
/// VirtualizingStackPanel.MeasureOverride when a CollectionContainer is cleared and refilled while
/// the virtualized list is live (e.g. on library sync/track reload). Owned rows with a coalesced
/// reset mirror are stable for Clear()+Add() reloads.
/// </summary>
public partial class VirtualizingTrackList : UserControl
{
    public static readonly DependencyProperty ItemsSourceProperty = DependencyProperty.Register(
        nameof(ItemsSource), typeof(IEnumerable), typeof(VirtualizingTrackList),
        new PropertyMetadata(null, OnItemsSourceChanged));

    public static readonly DependencyProperty HeaderProperty = DependencyProperty.Register(
        nameof(Header), typeof(object), typeof(VirtualizingTrackList),
        new PropertyMetadata(null, OnHeaderChanged));

    public static readonly DependencyProperty HeaderTemplateProperty = DependencyProperty.Register(
        nameof(HeaderTemplate), typeof(DataTemplate), typeof(VirtualizingTrackList),
        new PropertyMetadata(null, OnHeaderChanged));

    public static readonly DependencyProperty ContentMarginProperty = DependencyProperty.Register(
        nameof(ContentMargin), typeof(Thickness), typeof(VirtualizingTrackList),
        new PropertyMetadata(new Thickness(0), OnContentMarginChanged));

    private readonly TrackListTemplateSelector _selector = new();
    private INotifyCollectionChanged? _observedSource;
    private ObservableCollection<object>? _rows;
    private bool _syncScheduled;
    private int _syncGeneration;

    public VirtualizingTrackList()
    {
        InitializeComponent();
        ItemsHost.ItemTemplateSelector = _selector;
        UpdateContentMargin();
    }

    public IEnumerable? ItemsSource
    {
        get => (IEnumerable?)GetValue(ItemsSourceProperty);
        set => SetValue(ItemsSourceProperty, value);
    }

    public object? Header
    {
        get => GetValue(HeaderProperty);
        set => SetValue(HeaderProperty, value);
    }

    public DataTemplate? HeaderTemplate
    {
        get => (DataTemplate?)GetValue(HeaderTemplateProperty);
        set => SetValue(HeaderTemplateProperty, value);
    }

    public Thickness ContentMargin
    {
        get => (Thickness)GetValue(ContentMarginProperty);
        set => SetValue(ContentMarginProperty, value);
    }

    private static void OnItemsSourceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        => ((VirtualizingTrackList)d).RebuildSource();

    private static void OnHeaderChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        => ((VirtualizingTrackList)d).RebuildSource();

    private static void OnContentMarginChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        => ((VirtualizingTrackList)d).UpdateContentMargin();

    private void UpdateContentMargin() => ItemsHost.Margin = ContentMargin;

    private void RebuildSource()
    {
        DetachSource();
        _syncGeneration++;
        _syncScheduled = false;
        _selector.Header = Header;
        _selector.HeaderTemplate = HeaderTemplate;
        _selector.TrackTemplate = (DataTemplate)FindResource("TrackRowTemplate");

        if (Header is null)
        {
            // No header: the ListView can bind the source directly (normal ObservableCollection path).
            _rows = null;
            ItemsHost.ItemsSource = ItemsSource;
            return;
        }

        if (ItemsSource is INotifyCollectionChanged observable)
        {
            _observedSource = observable;
            observable.CollectionChanged += OnSourceCollectionChanged;
        }
        SetRows(BuildRows());
    }

    private void DetachSource()
    {
        if (_observedSource is not null)
        {
            _observedSource.CollectionChanged -= OnSourceCollectionChanged;
            _observedSource = null;
        }
    }

    private List<object> BuildRows()
    {
        var rows = new List<object>();
        if (Header is not null) rows.Add(Header);
        if (ItemsSource is not null)
        {
            foreach (var item in ItemsSource)
                if (item is not null) rows.Add(item);
        }
        return rows;
    }

    private void SetRows(List<object> rows)
    {
        _rows = new ObservableCollection<object>(rows);
        ItemsHost.ItemsSource = _rows;
    }

    private void OnSourceCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (Header is null || _rows is null) return;
        // A Clear() followed by Add() loop (library reload) is coalesced into one reset, so the
        // VirtualizingStackPanel never sees a half-rebuilt CompositeCollectionView.
        if (e.Action == NotifyCollectionChangedAction.Reset || e.OldStartingIndex < 0 && e.Action != NotifyCollectionChangedAction.Add)
        {
            ScheduleFullSync();
            return;
        }
        if (_syncScheduled) return;

        const int headerOffset = 1;
        try
        {
            switch (e.Action)
            {
                case NotifyCollectionChangedAction.Add when e.NewItems is not null:
                {
                    var start = e.NewStartingIndex < 0
                        ? _rows.Count
                        : Math.Clamp(e.NewStartingIndex + headerOffset, headerOffset, _rows.Count);
                    foreach (var item in e.NewItems)
                        if (item is not null) _rows.Insert(start++, item);
                    break;
                }
                case NotifyCollectionChangedAction.Remove when e.OldItems is not null:
                {
                    var start = e.OldStartingIndex < 0 ? -1 : e.OldStartingIndex + headerOffset;
                    if (start < headerOffset || start >= _rows.Count) { ScheduleFullSync(); break; }
                    for (int i = 0; i < e.OldItems.Count && start < _rows.Count; i++) _rows.RemoveAt(start);
                    break;
                }
                case NotifyCollectionChangedAction.Replace when e.NewItems is not null && e.OldItems is not null:
                {
                    var start = e.NewStartingIndex < 0 ? -1 : e.NewStartingIndex + headerOffset;
                    if (start < headerOffset || start + e.NewItems.Count > _rows.Count) { ScheduleFullSync(); break; }
                    for (int i = 0; i < e.NewItems.Count; i++)
                        _rows[start + i] = e.NewItems[i] ?? Header;
                    break;
                }
                case NotifyCollectionChangedAction.Move when e.NewStartingIndex >= 0 && e.OldStartingIndex >= 0:
                {
                    var oldIndex = e.OldStartingIndex + headerOffset;
                    var newIndex = e.NewStartingIndex + headerOffset;
                    if (oldIndex < headerOffset || newIndex < headerOffset || oldIndex >= _rows.Count || newIndex >= _rows.Count)
                    {
                        ScheduleFullSync();
                        break;
                    }
                    _rows.Move(oldIndex, newIndex);
                    break;
                }
                default:
                    ScheduleFullSync();
                    break;
            }
        }
        catch
        {
            // Any unexpected change shape falls back to a full, coalesced rebuild.
            ScheduleFullSync();
        }
    }

    private void ScheduleFullSync()
    {
        if (_syncScheduled) return;
        _syncScheduled = true;
        var generation = ++_syncGeneration;
        _ = Dispatcher.BeginInvoke(DispatcherPriority.DataBind, new Action(() =>
        {
            if (generation != _syncGeneration || !_syncScheduled) return;
            _syncScheduled = false;
            SetRows(BuildRows());
        }));
    }

    private sealed class TrackListTemplateSelector : DataTemplateSelector
    {
        public object? Header { get; set; }
        public DataTemplate? HeaderTemplate { get; set; }
        public DataTemplate? TrackTemplate { get; set; }

        public override DataTemplate? SelectTemplate(object item, DependencyObject container)
        {
            if (Header is not null && ReferenceEquals(item, Header))
                return HeaderTemplate ?? TrackTemplate;
            return TrackTemplate;
        }
    }
}
