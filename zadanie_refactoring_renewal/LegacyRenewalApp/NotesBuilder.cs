using System;
using System.Text;

namespace LegacyRenewalApp
{
    public sealed class NotesBuilder
    {
        private readonly StringBuilder _sb = new StringBuilder();

        public void Add(string note)
        {
            if (string.IsNullOrEmpty(note))
            {
                return;
            }

            _sb.Append(note);
        }

        public override string ToString() => _sb.ToString();

        public string BuildTrimmed() => _sb.ToString().Trim();
    }
}

