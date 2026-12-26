using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace uy.federicod.dnsmanager.logic.Models
{
    public class DnsRecordModel
    {
        public string Id { get; set; } = string.Empty;           // Cloudflare record Id
        public string Type { get; set; } = string.Empty;         // A | CNAME | TXT | MX
        public string Name { get; set; } = string.Empty;         // FQDN
        public string Content { get; set; } = string.Empty;      // IP / hostname / text
        public int? Priority { get; set; }
        public bool Deletable { get; set; }      // false para el registro base
        public bool IsBaseRecord { get; set; }   // A o CNAME inicial
    }
}
