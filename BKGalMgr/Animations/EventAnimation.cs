using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Reflection;
using System.Runtime.CompilerServices;
using CommunityToolkit.WinUI.Animations;

namespace BKGalMgr.Animations;

public sealed class EventAnimation : DependencyObject
{
    public static readonly DependencyProperty EventNameProperty = DependencyProperty.Register(
        nameof(EventName),
        typeof(string),
        typeof(EventAnimation),
        new PropertyMetadata(string.Empty)
    );

    public static readonly DependencyProperty AnimationProperty = DependencyProperty.Register(
        nameof(Animation),
        typeof(AnimationSet),
        typeof(EventAnimation),
        new PropertyMetadata(null)
    );

    public string EventName
    {
        get => (string)GetValue(EventNameProperty);
        set => SetValue(EventNameProperty, value);
    }

    public AnimationSet Animation
    {
        get => (AnimationSet)GetValue(AnimationProperty);
        set => SetValue(AnimationProperty, value);
    }
}

public sealed class EventAnimationCollection : ObservableCollection<EventAnimation> { }

public static class EventAnimations
{
    private static readonly MethodInfo OnEventMethod = typeof(EventSubscription)
        .GetTypeInfo()
        .GetDeclaredMethod(nameof(EventSubscription.OnEvent))!;

    private static readonly ConditionalWeakTable<UIElement, List<EventSubscription>> Subscriptions = new();

    public static readonly DependencyProperty ItemsProperty = DependencyProperty.RegisterAttached(
        "Items",
        typeof(EventAnimationCollection),
        typeof(EventAnimations),
        new PropertyMetadata(null, OnItemsChanged)
    );

    public static EventAnimationCollection GetItems(DependencyObject obj)
    {
        if (obj.GetValue(ItemsProperty) is not EventAnimationCollection collection)
        {
            collection = new EventAnimationCollection();
            obj.SetValue(ItemsProperty, collection);
        }
        return collection;
    }

    public static void SetItems(DependencyObject obj, EventAnimationCollection value) =>
        obj.SetValue(ItemsProperty, value);

    private static void OnItemsChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not UIElement element)
            return;

        DetachAll(element);

        if (e.NewValue is not EventAnimationCollection items)
            return;

        var list = Subscriptions.GetOrCreateValue(element);
        foreach (var entry in items)
        {
            if (string.IsNullOrEmpty(entry.EventName) || entry.Animation is null)
                continue;

            var sub = new EventSubscription(element, entry.EventName, entry.Animation);
            sub.Register();
            list.Add(sub);
        }
    }

    private static void DetachAll(UIElement element)
    {
        if (!Subscriptions.TryGetValue(element, out var list))
            return;

        foreach (var sub in list)
        {
            sub.Unregister();
        }
        list.Clear();
    }

    private sealed class EventSubscription
    {
        private readonly UIElement _source;
        private readonly string _eventName;
        private readonly AnimationSet _animation;
        private EventInfo _eventInfo;
        private Delegate _eventHandler;

        public EventSubscription(UIElement source, string eventName, AnimationSet animation)
        {
            _source = source;
            _eventName = eventName;
            _animation = animation;
        }

        public void Register()
        {
            if (_eventHandler is not null || string.IsNullOrEmpty(_eventName))
                return;

            _eventInfo = _source.GetType().GetRuntimeEvent(_eventName);
            if (_eventInfo?.EventHandlerType is null)
                return;

            _eventHandler = OnEventMethod.CreateDelegate(_eventInfo.EventHandlerType, this);
            _eventInfo.AddEventHandler(_source, _eventHandler);
        }

        public void Unregister()
        {
            if (_eventHandler is null || _eventInfo is null)
                return;

            _eventInfo.RemoveEventHandler(_source, _eventHandler);
            _eventHandler = null;
            _eventInfo = null;
        }

        internal void OnEvent(object sender, object eventArgs)
        {
            _animation.Start(_source);
        }
    }
}
