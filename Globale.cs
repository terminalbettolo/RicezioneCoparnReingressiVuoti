using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace RicezioneCoparnReingressiVuoti
{
    internal class Globale
    {
        public static string StepDB = "server=10.60.2.16;database=STEP_PROD;uid=bettoloservice_ro;pwd=bettoloservice_ro";
        public static string PathOrigine = @"/ftpsite/lenavige/edifact/in/coparn_vuoti/"; //mi aspetto che qui ci siano i coparn dei vuoti che devono rientrare al terminal
        public static string PathDestinazione = @"/ftpsite/lenavige/edifact/in/coparn_parsed/";  //questa è la directory dove Copas va a leggere tutti i coparn sia dei pieni che dei vuoti
        public static string PathArchivio = @"/ftpsite/lenavige/edifact/in/coparn/ArchivioCancellati/";
        public static string ServerFTP = "ftp.terminalbettolo.com";
        public static string UtenteFTP = "copas";
        public static string PasswordFTP = @"u/SWc0p@$";
    }
}
