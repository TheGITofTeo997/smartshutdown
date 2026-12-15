# Sicurezza di SmartShutdown 2.0

- L'app importa i byte della chiave privata e l'eventuale passphrase per host; non memorizza il percorso sorgente. Cifra i due valori insieme con Windows DPAPI CurrentUser e associa il record all'ID del dispositivo. L'impronta della **chiave pubblica** del server non è un segreto.
- Le password SSH e sudo, se impostate, sono cifrate a riposo con DPAPI CurrentUser in un record distinto, legato a host, porta, utente SSH e ID dispositivo. L'autenticazione SSH con password non fa fallback da una chiave rifiutata. L'impronta verificata resta obbligatoria.
- La cifratura a riposo non difende da un altro processo eseguito come lo stesso utente o da un PC compromesso. La chiave viene decifrata in memoria durante l'uso. Non distribuire il file delle impostazioni e non dare per scontato che una copia delle credenziali si apra sotto un altro account.
- SmartShutdown non modifica e non cancella le chiavi da cui importi. Proteggi anche la copia originale.
- Rilevamento senza login e verifica esplicita dell'impronta sono separati. La connessione di spegnimento rifiuta impronte diverse e non accetta automaticamente chiavi nuove. Un cambio di indirizzo o porta richiede una nuova verifica.
- Un codice di uscita zero e la conseguente perdita di raggiungibilità sono segnali operativi, non una verifica fisica. Se l'ultimo comando SSH non restituisce esito verificabile il PC rimane acceso anche se il remoto potrebbe essersi spento.
