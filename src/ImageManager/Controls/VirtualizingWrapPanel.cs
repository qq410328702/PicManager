using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using ImageManager.ViewModels;

namespace ImageManager.Controls;

/// <summary>
/// A virtualizing wrap panel that supports smooth pixel-based scrolling.
/// Inherits from VirtualizingPanel and implements IScrollInfo to provide
/// efficient container generation/recycling for only visible items.
/// Designed to replace the standard WrapPanel in ItemsPanelTemplate
/// for large collections (10,000+ items).
/// (Requirements: 1.1, 1.2, 1.3, 1.4)
/// </summary>
public class VirtualizingWrapPanel : VirtualizingPanel, IScrollInfo
{
    #region Dependency Properties

    /// <summary>
    /// The fixed width of each child item.
    /// </summary>
    public static readonly DependencyProperty ItemWidthProperty =
        DependencyProperty.Register(
            nameof(ItemWidth),
            typeof(double),
            typeof(VirtualizingWrapPanel),
            new FrameworkPropertyMetadata(200.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    /// <summary>
    /// The fixed height of each child item.
    /// </summary>
    public static readonly DependencyProperty ItemHeightProperty =
        DependencyProperty.Register(
            nameof(ItemHeight),
            typeof(double),
            typeof(VirtualizingWrapPanel),
            new FrameworkPropertyMetadata(230.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

    public double ItemWidth
    {
        get => (double)GetValue(ItemWidthProperty);
        set => SetValue(ItemWidthProperty, value);
    }

    public double ItemHeight
    {
        get => (double)GetValue(ItemHeightProperty);
        set => SetValue(ItemHeightProperty, value);
    }

    #endregion

    #region IScrollInfo Properties

    public ScrollViewer? ScrollOwner { get; set; }
    public bool CanHorizontallyScroll { get; set; }
    public bool CanVerticallyScroll { get; set; }

    private double _extentWidth;
    private double _extentHeight;
    private double _viewportWidth;
    private double _viewportHeight;
    private double _horizontalOffset;
    private double _verticalOffset;

    public double ExtentWidth => _extentWidth;
    public double ExtentHeight => _extentHeight;
    public double ViewportWidth => _viewportWidth;
    public double ViewportHeight => _viewportHeight;
    public double HorizontalOffset => _horizontalOffset;
    public double VerticalOffset => _verticalOffset;

    #endregion

    #region Scroll Constants

    private const double ScrollLineDelta = 16.0;
    private const double ScrollWheelDelta = 48.0;

    #endregion

    #region Layout State

    /// <summary>
    /// Number of items per row, calculated during measure.
    /// </summary>
    private int _itemsPerRow = 1;

    #endregion

    #region MeasureOverride

    /// <summary>
    /// Measures the panel and generates/recycles containers for visible items only.
    /// Steps:
    /// 1. Calculate items per row based on available width and ItemWidth
    /// 2. Calculate total rows and extent height
    /// 3. Determine visible row range based on vertical offset and viewport
    /// 4. Generate containers only for visible items
    /// 5. Recycle containers that are no longer visible
    /// </summary>
    protected override Size MeasureOverride(Size availableSize)
    {
        var itemsControl = ItemsControl.GetItemsOwner(this);
        if (itemsControl == null)
            return default;

        var totalItems = itemsControl.Items.Count;
        if (totalItems == 0)
        {
            UpdateScrollInfo(availableSize, new Size(0, 0));
            return default;
        }

        var itemWidth = ItemWidth;
        var itemHeight = ItemHeight;

        // 1. Calculate items per row (Requirement 1.3: adaptive wrap layout)
        var availableWidth = double.IsInfinity(availableSize.Width) ? _viewportWidth : availableSize.Width;
        if (availableWidth <= 0)
            availableWidth = itemWidth;

        _itemsPerRow = Math.Max(1, (int)(availableWidth / itemWidth));

        // 2. Calculate total rows and extent
        var totalRows = (int)Math.Ceiling((double)totalItems / _itemsPerRow);
        var extentHeight = totalRows * itemHeight;
        var extentWidth = availableWidth;

        // 3. Determine visible row range (Requirement 1.2: only instantiate visible containers)
        var firstVisibleRow = (int)Math.Floor(_verticalOffset / itemHeight);
        var lastVisibleRow = (int)Math.Ceiling((_verticalOffset + availableSize.Height) / itemHeight) - 1;

        // Clamp to valid range
        firstVisibleRow = Math.Max(0, firstVisibleRow);
        lastVisibleRow = Math.Min(totalRows - 1, lastVisibleRow);

        // Calculate visible item range
        var firstVisibleIndex = firstVisibleRow * _itemsPerRow;
        var lastVisibleIndex = Math.Min(((lastVisibleRow + 1) * _itemsPerRow) - 1, totalItems - 1);

        // 4. Generate containers for visible items using IItemContainerGenerator
        var generator = ItemContainerGenerator;
        var generatorPosition = generator.GeneratorPositionFromIndex(firstVisibleIndex);
        var childIndex = (generatorPosition.Offset == 0) ? generatorPosition.Index : generatorPosition.Index + 1;

        using (generator.StartAt(generatorPosition, GeneratorDirection.Forward, true))
        {
            for (var itemIndex = firstVisibleIndex; itemIndex <= lastVisibleIndex; itemIndex++)
            {
                bool isNewlyRealized;
                var child = (UIElement)generator.GenerateNext(out isNewlyRealized);

                if (isNewlyRealized)
                {
                    if (childIndex >= InternalChildren.Count)
                    {
                        AddInternalChild(child);
                    }
                    else
                    {
                        InsertInternalChild(childIndex, child);
                    }
                    generator.PrepareItemContainer(child);

                    // Trigger thumbnail reload for items that had their thumbnail
                    // released during container recycling (Requirement 10.2)
                    TriggerThumbnailReload(child);
                }

                child.Measure(new Size(itemWidth, itemHeight));
                childIndex++;
            }
        }

        // 5. Recycle containers that are no longer visible
        CleanUpItems(firstVisibleIndex, lastVisibleIndex);

        // Update scroll info
        var extent = new Size(extentWidth, extentHeight);
        UpdateScrollInfo(availableSize, extent);

        return availableSize;
    }

    #endregion

    #region ArrangeOverride

    /// <summary>
    /// Arranges visible containers in a grid layout.
    /// Each container is positioned based on its item index, calculated
    /// relative to the current vertical scroll offset.
    /// </summary>
    protected override Size ArrangeOverride(Size finalSize)
    {
        var itemWidth = ItemWidth;
        var itemHeight = ItemHeight;

        for (var i = 0; i < InternalChildren.Count; i++)
        {
            var child = InternalChildren[i];
            var itemIndex = ItemContainerGenerator.IndexFromGeneratorPosition(new GeneratorPosition(i, 0));

            if (itemIndex < 0)
                continue;

            var row = itemIndex / _itemsPerRow;
            var col = itemIndex % _itemsPerRow;

            var x = col * itemWidth;
            var y = row * itemHeight - _verticalOffset;

            child.Arrange(new Rect(x, y, itemWidth, itemHeight));
        }

        return finalSize;
    }

    #endregion

    #region Container Cleanup

    /// <summary>
    /// Removes (recycles) containers that are outside the visible range.
    /// Iterates children in reverse to safely remove by index.
    /// Also releases thumbnail memory for recycled containers (Requirement 10.1).
    /// </summary>
    private void CleanUpItems(int firstVisibleIndex, int lastVisibleIndex)
    {
        var children = InternalChildren;
        var generator = ItemContainerGenerator;

        for (var i = children.Count - 1; i >= 0; i--)
        {
            var position = new GeneratorPosition(i, 0);
            var itemIndex = generator.IndexFromGeneratorPosition(position);

            if (itemIndex < firstVisibleIndex || itemIndex > lastVisibleIndex)
            {
                // Release thumbnail memory before removing the container
                // (Requirement 10.1: release thumbnail memory on container recycle)
                ReleaseThumbnail(children[i]);

                generator.Remove(position, 1);
                RemoveInternalChildRange(i, 1);
            }
        }
    }

    /// <summary>
    /// Releases the thumbnail BitmapImage memory for a container being recycled.
    /// Prevents memory growth when scrolling through large collections.
    /// (Requirement 10.1)
    /// </summary>
    private static void ReleaseThumbnail(UIElement container)
    {
        if (container is ContentPresenter presenter && presenter.Content is ThumbnailItem item)
        {
            item.Thumbnail = null;
        }
        else if (container is FrameworkElement fe && fe.DataContext is ThumbnailItem thumbnailItem)
        {
            thumbnailItem.Thumbnail = null;
        }
    }

    /// <summary>
    /// Triggers an async thumbnail reload for a container whose item had its
    /// thumbnail previously released during container recycling.
    /// The reload goes through the ThumbnailService cache pipeline
    /// (memory LRU → disk cache), avoiding regeneration.
    /// (Requirements: 10.2, 10.3)
    /// </summary>
    private static void TriggerThumbnailReload(UIElement container)
    {
        ThumbnailItem? item = null;

        if (container is ContentPresenter presenter && presenter.Content is ThumbnailItem presenterItem)
        {
            item = presenterItem;
        }
        else if (container is FrameworkElement fe && fe.DataContext is ThumbnailItem feItem)
        {
            item = feItem;
        }

        if (item != null)
        {
            // Fire and forget - the async reload will update the Thumbnail property
            // which triggers PropertyChanged and updates the UI binding automatically.
            _ = item.ReloadThumbnailIfNeededAsync();
        }
    }

    #endregion

    #region Scroll Info Update

    /// <summary>
    /// Updates the scroll extent, viewport, and clamps the offset.
    /// Notifies the ScrollOwner if any values changed.
    /// </summary>
    private void UpdateScrollInfo(Size viewport, Size extent)
    {
        var changed = false;

        if (!AreClose(_viewportWidth, viewport.Width) || !AreClose(_viewportHeight, viewport.Height))
        {
            _viewportWidth = viewport.Width;
            _viewportHeight = viewport.Height;
            changed = true;
        }

        if (!AreClose(_extentWidth, extent.Width) || !AreClose(_extentHeight, extent.Height))
        {
            _extentWidth = extent.Width;
            _extentHeight = extent.Height;
            changed = true;
        }

        // Clamp vertical offset
        var maxOffset = Math.Max(0, _extentHeight - _viewportHeight);
        if (_verticalOffset > maxOffset)
        {
            _verticalOffset = maxOffset;
            changed = true;
        }

        if (changed)
        {
            ScrollOwner?.InvalidateScrollInfo();
        }
    }

    private static bool AreClose(double a, double b)
    {
        return Math.Abs(a - b) < 0.001;
    }

    #endregion

    #region IScrollInfo Methods

    // Vertical scrolling (Requirement 1.4: pixel-level smooth scrolling)

    public void LineUp() => SetVerticalOffset(_verticalOffset - ScrollLineDelta);
    public void LineDown() => SetVerticalOffset(_verticalOffset + ScrollLineDelta);
    public void PageUp() => SetVerticalOffset(_verticalOffset - _viewportHeight);
    public void PageDown() => SetVerticalOffset(_verticalOffset + _viewportHeight);
    public void MouseWheelUp() => SetVerticalOffset(_verticalOffset - ScrollWheelDelta);
    public void MouseWheelDown() => SetVerticalOffset(_verticalOffset + ScrollWheelDelta);

    // Horizontal scrolling (not used in wrap panel, but required by IScrollInfo)

    public void LineLeft() => SetHorizontalOffset(_horizontalOffset - ScrollLineDelta);
    public void LineRight() => SetHorizontalOffset(_horizontalOffset + ScrollLineDelta);
    public void PageLeft() => SetHorizontalOffset(_horizontalOffset - _viewportWidth);
    public void PageRight() => SetHorizontalOffset(_horizontalOffset + _viewportWidth);
    public void MouseWheelLeft() => SetHorizontalOffset(_horizontalOffset - ScrollWheelDelta);
    public void MouseWheelRight() => SetHorizontalOffset(_horizontalOffset + ScrollWheelDelta);

    public void SetHorizontalOffset(double offset)
    {
        offset = Math.Max(0, Math.Min(offset, _extentWidth - _viewportWidth));
        if (!AreClose(_horizontalOffset, offset))
        {
            _horizontalOffset = offset;
            InvalidateMeasure();
            ScrollOwner?.InvalidateScrollInfo();
        }
    }

    public void SetVerticalOffset(double offset)
    {
        offset = Math.Max(0, Math.Min(offset, _extentHeight - _viewportHeight));
        if (!AreClose(_verticalOffset, offset))
        {
            _verticalOffset = offset;
            InvalidateMeasure();
            ScrollOwner?.InvalidateScrollInfo();
        }
    }

    public Rect MakeVisible(Visual visual, Rect rectangle)
    {
        if (visual is UIElement element)
        {
            var index = InternalChildren.IndexOf(element);
            if (index >= 0)
            {
                var itemIndex = ItemContainerGenerator.IndexFromGeneratorPosition(
                    new GeneratorPosition(index, 0));

                if (itemIndex >= 0)
                {
                    var row = itemIndex / _itemsPerRow;
                    var itemTop = row * ItemHeight;
                    var itemBottom = itemTop + ItemHeight;

                    // Scroll to make the item visible
                    if (itemTop < _verticalOffset)
                    {
                        SetVerticalOffset(itemTop);
                    }
                    else if (itemBottom > _verticalOffset + _viewportHeight)
                    {
                        SetVerticalOffset(itemBottom - _viewportHeight);
                    }
                }
            }
        }

        return rectangle;
    }

    #endregion

    #region ItemsChanged Override

    /// <summary>
    /// Called when the Items collection changes.
    /// Resets scroll position and invalidates layout when items are reset.
    /// </summary>
    protected override void OnItemsChanged(object sender, ItemsChangedEventArgs args)
    {
        base.OnItemsChanged(sender, args);

        switch (args.Action)
        {
            case System.Collections.Specialized.NotifyCollectionChangedAction.Reset:
                _verticalOffset = 0;
                InvalidateMeasure();
                ScrollOwner?.InvalidateScrollInfo();
                break;

            case System.Collections.Specialized.NotifyCollectionChangedAction.Remove:
            case System.Collections.Specialized.NotifyCollectionChangedAction.Replace:
                InvalidateMeasure();
                break;

            case System.Collections.Specialized.NotifyCollectionChangedAction.Add:
                InvalidateMeasure();
                break;
        }
    }

    #endregion
}
