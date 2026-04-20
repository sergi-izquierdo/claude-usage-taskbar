// Resolve ambiguity between WPF and WinForms types when UseWindowsForms=true
global using Application = System.Windows.Application;
global using Color = System.Windows.Media.Color;
global using MessageBox = System.Windows.MessageBox;
global using MessageBoxButton = System.Windows.MessageBoxButton;
global using MessageBoxImage = System.Windows.MessageBoxImage;
global using Point = System.Windows.Point;
global using Size = System.Windows.Size;
