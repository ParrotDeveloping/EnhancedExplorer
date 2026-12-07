// UseWPF (for the 3D model viewer) removes System.IO from the implicit usings, because
// System.Windows.Shapes.Path clashes with System.IO.Path. This app never imports WPF shapes globally.
global using System.IO;
