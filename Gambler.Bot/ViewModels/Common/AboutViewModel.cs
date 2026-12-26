using Gambler.Bot.Classes;
using ActiproSoftware.Extensions;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;

namespace Gambler.Bot.ViewModels.Common
{
    public  class AboutViewModel:ViewModelBase
    {
        public string Version { get; set; }
        public string Author { get; set; }
        public string Description { get; set; }
        public string License { get; set; }
        public string Copyright { get; set; }
        public string Acknowledgements { get; set; }
        public AboutViewModel(ILogger logger):base(logger)
        {
            Version = App.GetVersion();
            Author = "Seuntjie";
            Description = Loc.Text("Common.About.DescriptionText");
            License = "MIT";
            Copyright = Loc.Text("Common.About.CopyrightText", DateTime.Today.Year);
            Acknowledgements = Loc.Text("Common.About.AcknowledgementsText");
        }
    }
}
