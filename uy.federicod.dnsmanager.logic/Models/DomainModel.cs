using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace uy.federicod.dnsmanager.logic.Models
{
    public class DomainModel
    {
        public string DomainName { get; set; } = string.Empty;
        public string AccountId { get; set; } = string.Empty;
        public string ZoneId { get; set; } = string.Empty;
        public string? ZoneName { get; set; }
        public string DelegationType { get; set; } // Delegated | Hosted
        public string? HostedRecordType { get; set; } // A | CNAME for Hosted domains
        public List<string>? NameServers { get; set; }

        public DomainModel()
        {
            DelegationType = "Hosted";
        }
    }
}
