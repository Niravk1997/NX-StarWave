// Stand-in for the WPF half of the Create Custom Math Expression window (only its data class is under test)
namespace Create_Custom_Math_Expression_Node
{
    public partial class Create_Custom_Math_Expression_Window
    {
        public event System.ComponentModel.PropertyChangedEventHandler PropertyChanged;
        private void NotifyPropertyChanged([System.Runtime.CompilerServices.CallerMemberName] string name = null)
            => PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(name));
    }
}
