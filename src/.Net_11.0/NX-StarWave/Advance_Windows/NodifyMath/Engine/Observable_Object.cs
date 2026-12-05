using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace NodifyMath
{
    /// <summary>INotifyPropertyChanged base for the NodifyMath view models.</summary>
    public abstract class Observable_Object : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;

        protected bool Set<T>(ref T field, T value, [CallerMemberName] string name = null)
        {
            if (EqualityComparer<T>.Default.Equals(field, value)) return false;
            field = value;
            Raise(name);
            return true;
        }

        protected void Raise([CallerMemberName] string name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }

    /// <summary>Minimal ICommand. Parameterless and typed variants.</summary>
    public sealed class Relay_Command : ICommand
    {
        private readonly Action<object> Run;
        private readonly Func<object, bool> Can_Run;

        public Relay_Command(Action run, Func<bool> can_Run = null)
            : this(_ => run(), can_Run == null ? null : new Func<object, bool>(_ => can_Run())) { }

        public Relay_Command(Action<object> run, Func<object, bool> can_Run = null)
        {
            Run = run;
            Can_Run = can_Run;
        }

        public event EventHandler CanExecuteChanged;

        public bool CanExecute(object parameter) => Can_Run == null || Can_Run(parameter);

        public void Execute(object parameter) => Run(parameter);

        public void Raise_Can_Execute_Changed() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }
}
