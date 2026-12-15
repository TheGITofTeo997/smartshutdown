# SmartShutdown 2.0 | Windows portatile

Scarica lo ZIP dalla [release 2.0.0](https://github.com/TheGITofTeo997/smartshutdown/releases/tag/v2.0.0). Estrai lo ZIP e avvia `SmartShutdown.exe` su Windows x64. Non richiede installer né un runtime .NET separato. Non è firmato digitalmente.

- **This PC** è già presente al primo avvio. Nessuna scheda è preselezionata e nessun endpoint personale è preconfigurato.
- **Add** aggiunge un dispositivo Debian o OPNsense. Puoi cambiare nome e icona (ICO, PNG, JPEG, BMP) dalla matita. La X rimuove la voce e le sue credenziali salvate.
- **Chiavetta**: importa la chiave privata, inserisci l'eventuale passphrase per quel dispositivo e salva l'impronta SHA256 del server. **Rileva** legge l'impronta senza login. Confrontala con quella ottenuta da una console fidata (per esempio con `ssh-keygen -lf /etc/ssh/ssh_host_ed25519_key.pub` se viene presentata la chiave ED25519). Non approvare un'impronta inattesa.
- Debian usa la procedura del vecchio DNS Server. OPNsense mantiene il tentativo menu e il comando di arresto del vecchio ProtectLi. Windows spegne solo il PC locale, per ultimo.
- Se hai selezionato **This PC**, al primo errore su un remoto la sequenza si ferma e non invia lo spegnimento al PC. Anche un timeout, un arresto non verificabile o un annullamento bloccano il PC. Comandi già inviati non sono annullabili. Le sonde ping/SSH misurano la raggiungibilità, non l'alimentazione.
- L'app salva le impostazioni in `%LOCALAPPDATA%\SmartShutdown\devices.v2.json`. È portatile come eseguibile; le credenziali restano legate al profilo Windows, non si spostano con l'EXE. Non importa le impostazioni della 1.x e non modifica i file SSH originali. Vedi [SECURITY.md](SECURITY.md).

## Compilazione e prova isolata
```powershell
dotnet publish SmartShutdown/SmartShutdown.vbproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:RuntimeFrameworkVersion=10.0.14 -o ./artifacts/portable-win-x64
```
`SmartShutdown.exe --self-test C:\percorso\risultato.txt` usa solo impostazioni temporanee e procedure simulate: non contatta né spegne i dispositivi.
