namespace Gambler.Bot.Classes
{
    /// <summary>The settings screen's fields for one database type.</summary>
    public interface iDatabaseForm
    {
        /// <summary>Fills the form from the connection string saved for this type, or with defaults for null.</summary>
        void Load(string savedConnection);

        /// <summary>Whether the user changed anything since <see cref="Load"/>.</summary>
        bool Changed { get; }

        string ConnectionString();
        string Provider();

        /// <summary>What is wrong with the form, or null when it can be saved.</summary>
        string Validate();
    }
}
