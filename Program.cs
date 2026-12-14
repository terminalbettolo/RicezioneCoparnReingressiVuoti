using System;
using System.Collections.Generic;
using System.Data;
using System.Data.SqlClient;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading.Tasks;

namespace RicezioneCoparnReingressiVuoti
{
    internal class Program
    {
        static void Main(string[] args)
        {
            //leggo tutti i file arrivati da MSC Italia: conterranno i coparn dei vuoti che devono rientrare al terminal

            int totaleRighe = 0;
            int totaleErrori = 0;

            try
            {
                // Recupero elenco dei nomi dei file FTP
                List<string> files = ElencoFileFTP();

                Console.WriteLine("File trovati: " + files.Count);

                foreach (string nomeFile in files)
                {
                    Console.WriteLine("Elaborazione file: " + nomeFile);

                    try
                    {
                        // 1. Leggo il container dal file FTP
                        string container = LeggiContainerFTP(nomeFile);

                        ScriviLog("FILE: " + nomeFile +" - CONTAINER: " + container);

                        // Eseguo il controllo 
                        bool trovato = BookingGiaPresente(container);

                        //Se il booking è già esistente non lo creo di nuovo
                        if (trovato)
                        {
                            //CancellaFileFTP(nomeFile); //per adesso lo sposto sul server FTP in una directory archivio, se poi funzona tutto lo cancello
                            SpostaFileFTP(nomeFile, Globale.PathArchivio);
                        }
                        else
                        {
                            SpostaFileFTP(nomeFile, Globale.PathDestinazione);
                        }
                    }
                    catch (Exception ex)
                    {
                        ScriviLog("ERRORE elaborazione file: " + nomeFile + " - " + ex.Message);

                        // Proseguo con il file successivo
                    }
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("Errore generale FTP: " + ex.Message);
            }

            Console.WriteLine("Elaborazione terminata");
            Console.WriteLine("Totale righe EQD: " + totaleRighe);
            Console.WriteLine("Totale errori SQL: " + totaleErrori);
        }



        // --------------------------------------------
        // LETTURA ELENCO dei nomi dei FILE FTP: i nomi dei file vengono restituiti in una lista
        // --------------------------------------------
        private static  List<string> ElencoFileFTP()
        {
            List<string> files = new List<string>();

            string url = Globale.ServerFTP.TrimEnd('/') +  "/" + Globale.PathOrigine.Trim('/');

            FtpWebRequest request = (FtpWebRequest)WebRequest.Create(url);

            request.Method = WebRequestMethods.Ftp.ListDirectory;

            request.Credentials = new NetworkCredential(Globale.UtenteFTP, Globale.PasswordFTP);

            request.UseBinary = true;
            request.UsePassive = true;
            request.KeepAlive = false;

            using (FtpWebResponse response = (FtpWebResponse)request.GetResponse())
            using (Stream stream = response.GetResponseStream())
            using (StreamReader reader = new StreamReader(stream))
            {
                string nomeFile;

                while ((nomeFile = reader.ReadLine()) != null)
                {
                    if (!string.IsNullOrWhiteSpace(nomeFile))
                    {
                        files.Add(nomeFile);
                    }
                }
            }

            return files;
        }




        // ==========================================
        // LETTURA CONTAINER DAL FILE FTP
        // ==========================================

        private static string LeggiContainerFTP(string nomeFile)
        {
            string url = Globale.ServerFTP + Globale.PathOrigine + Uri.EscapeDataString(nomeFile);

            FtpWebRequest request = (FtpWebRequest)WebRequest.Create(url);
            request.Method = WebRequestMethods.Ftp.DownloadFile;
            request.Credentials = new NetworkCredential(Globale.UtenteFTP, Globale.PasswordFTP);

            request.UsePassive = true;
            request.KeepAlive = false;
            request.UseBinary = true;

            string container = null;
            int numeroEQD = 0;

            using (FtpWebResponse response = (FtpWebResponse)request.GetResponse())
            using (Stream stream = response.GetResponseStream())
            using (StreamReader reader = new StreamReader(stream))
            {
                string riga;

                while ((riga = reader.ReadLine()) != null)
                {
                    // Gestisco anche eventuali segmenti EDIFACT separati dal carattere '
                    string[] segmenti = riga.Split('\'');
                    string Tempsegmento;

                    foreach (string segmento in segmenti)
                    {
                        Tempsegmento = segmento.Trim();

                        if (Tempsegmento.StartsWith("EQD+"))
                        {
                            numeroEQD++;

                            if (numeroEQD == 1)
                            {
                                container = EstraiContenitore(Tempsegmento);
                            }
                        }
                    }
                }
            }

            if (numeroEQD == 0)
            {
                throw new Exception(
                    "Nessun segmento EQD trovato");
            }

            if (numeroEQD > 1)
            {
                throw new Exception(
                    "Trovati più segmenti EQD nel file");
            }

            return container;
        }




        // --------------------------------------------
        // Restituisce il nome del contenitore DALLA RIGA EQD
        // --------------------------------------------
        private static string EstraiContenitore(string riga)
        {
            string[] campi = riga.Split('+');

            if (campi.Length < 3 ||
                campi[0] != "EQD" ||
                campi[1] != "CN")
            {
                throw new Exception("Segmento EQD non valido: " + riga);
            }

            string container = campi[2].Trim();

            if (string.IsNullOrWhiteSpace(container))
            {
                throw new Exception("Container mancante: " + riga);
            }

            return container;
        }




       private static bool BookingGiaPresente(string Contenitore)
        {
            string comando;

            DateTime oggi = DateTime.Now;
            // Aggiungi un giorno
            DateTime domani = oggi.AddDays(1);
            string dataFormattata = domani.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture).PadLeft(10) + " 00:00:00";

            //metto che la data deve essere maggiore di domani perchè dovrebbe essere maggiore di oggi alle 23:59
            comando = "SELECT orderline.id FROM [STEP_PROD].[dbo].[Orders], orderline  ";
            comando = comando + " where orders.id = orderline.OrderId and orderreference = @contenitore and ordertypeid = 4 and expiredate > @data and orderline.linenumber >0 and orderline.commityn = 0";

            DataSet sIdBooking = new DataSet();

            try
            {



                using (SqlConnection cnsql = new SqlConnection(Globale.StepDB))
                {
                    using (SqlCommand cmd = new SqlCommand(comando, cnsql))
                    {
                        cmd.Parameters.AddWithValue("@contenitore", Contenitore);
                        cmd.Parameters.AddWithValue("@data", dataFormattata);
                        cnsql.Open();

                        SqlDataAdapter adp2 = new SqlDataAdapter(cmd);
                        adp2.Fill(sIdBooking, "IDBooking"); //IDBooking è il nome della tabella virtuale
                        adp2.Dispose();
                    }
                }

                if (sIdBooking.Tables["IDBooking"].Rows.Count > 0)
                {
                    return (true);
                }
                else
                {
                    return (false);
                }

            } //fine try
            catch (Exception ex)
            {
                //File.AppendAllText(HttpContext.Current.Server.MapPath("~/") + "/LogCoparn.txt", ex.Message + Environment.NewLine + Environment.NewLine);
                //sendEmail("web service x GateOnLine (CreaCoparn) ha generato un'eccezione Problema non meglio definito: " + ex.Message, destinatariMail);
                return false;
            }

        }


        //sposta il file sul server FTP in un'altra directory FTP con destinazione PathDest
        private static void SpostaFileFTP(string nomeFile, string PathDest)
        {
            string urlOrigine = Globale.ServerFTP + "/" + Globale.PathOrigine + nomeFile.TrimStart('/');

            PathDest = Globale.PathDestinazione + nomeFile;

            FtpWebRequest request = (FtpWebRequest)WebRequest.Create(urlOrigine);
            request.Method = WebRequestMethods.Ftp.Rename;

            request.Credentials = new NetworkCredential(Globale.UtenteFTP, Globale.PasswordFTP);

            request.RenameTo = PathDest;

            request.UsePassive = true;
            request.KeepAlive = false;

            using (FtpWebResponse response =
                   (FtpWebResponse)request.GetResponse())
            {
                Console.WriteLine(
                    "File spostato: " + nomeFile);
            }
        }



        private static void CancellaFileFTP(string nomeFile)
        {
            string url = Globale.ServerFTP + Globale.PathOrigine  + nomeFile.TrimStart('/');

            FtpWebRequest request = (FtpWebRequest)WebRequest.Create(url);

            request.Method = WebRequestMethods.Ftp.DeleteFile;

            request.Credentials = new NetworkCredential(Globale.UtenteFTP, Globale.PasswordFTP);

            request.UsePassive = true;
            request.KeepAlive = false;

            using (FtpWebResponse response = (FtpWebResponse)request.GetResponse())
            {
                Console.WriteLine("File cancellato: " + nomeFile);
            }

            // Registro la cancellazione nel file di log
            ScriviLog("CANCELLATO file FTP: " + nomeFile);
        }




        private static void ScriviLog(string messaggio)
        {
            string percorsoLog = @"C:\LogFTP\ElaborazioneFTP.log";

            string rigaLog = DateTime.Now.ToString("dd/MM/yyyy HH:mm:ss") +
                             " - " + messaggio;

            File.AppendAllText(
                percorsoLog,
                rigaLog + Environment.NewLine);
        }

    }

}


     


