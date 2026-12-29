using System;
using System.Collections.Generic;
using System.Text;
using BKGalMgr.ViewModels;
using Microsoft.UI.Xaml.Data;

namespace BKGalMgr.Converters;

public class PlayStatusToStyleConverter : IValueConverter
{
    private Style _playingStyle;
    private Style _pauseStyle;
    private Style _defaultStyle;

    public object Convert(object value, Type targetType, object parameter, string language)
    {
        return value switch
        {
            PlayStatus.Playing => _playingStyle ??= Application.Current.Resources["PlayingIconStyle"] as Style,
            PlayStatus.Pause => _pauseStyle ??= Application.Current.Resources["PauseIconStyle"] as Style,
            _ => _defaultStyle ??= Application.Current.Resources["DefaultIconStyle"] as Style,
        };
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language)
    {
        return DependencyProperty.UnsetValue;
    }
}
