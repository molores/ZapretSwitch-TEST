"""Headless entry point: runs Flowseal/tg-ws-proxy without its tray window."""
import socket

from proxy import raw_websocket, tg_ws_proxy


def set_sock_opts(transport, buffer_size):
    """Leaves the buffer sizes to Windows.

    The original sets them to 256 KB. That turns off the automatic sizing in Windows and limits each
    connection to 256 KB per round trip: about 5 MB/s at a delay of 50 ms.
    """
    sock = transport.get_extra_info('socket')
    if sock is not None:
        sock.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1)


for module in (raw_websocket, tg_ws_proxy):
    module.set_sock_opts  # stops here if a newer version no longer has it
    module.set_sock_opts = set_sock_opts

if __name__ == "__main__":
    tg_ws_proxy.main()
