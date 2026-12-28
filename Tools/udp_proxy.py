"""UDP ara sunucusu: istemci <-> kurucu arasında durur, kesme dosyası varken bütün trafiği atar."""
import select
import socket
import sys
from pathlib import Path

listen_port = int(sys.argv[1])
target = ("127.0.0.1", int(sys.argv[2]))
cut_file = Path(sys.argv[3])

front = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
front.bind(("127.0.0.1", listen_port))

outgoing = {}
clients = {}

while True:
    ready, _, _ = select.select([front, *clients], [], [], 0.5)
    cut = cut_file.exists()
    for item in ready:
        try:
            data, source = item.recvfrom(65535)
        except OSError:
            continue
        if cut:
            continue
        if item is front:
            if source not in outgoing:
                channel = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
                channel.bind(("127.0.0.1", 0))
                outgoing[source] = channel
                clients[channel] = source
            outgoing[source].sendto(data, target)
        else:
            front.sendto(data, clients[item])
