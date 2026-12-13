// Avisos en vivo. El navegador solo habla con la Web (/hubs/notificaciones, WebSockets); la Web reenvía lo que
// publica la API. Si el aviso es de la pantalla abierta se ofrece "Actualizar" en lugar de recargar sola, para no
// perder lo que el usuario está capturando.
(() => {
    const contenedor = document.getElementById('avisos-en-vivo');
    if (!contenedor || !window.signalR || !window.bootstrap) {
        return;
    }

    const conexion = new signalR.HubConnectionBuilder()
        .withUrl(contenedor.dataset.hub)
        .withAutomaticReconnect([0, 2000, 5000, 10000, 30000])
        .configureLogging(signalR.LogLevel.Warning)
        .build();

    const formatoHora = new Intl.DateTimeFormat('es-MX', { hour: '2-digit', minute: '2-digit' });

    // Una operación puede dejar varios registros en la bitácora (p. ej. uno interno y otro para Almacén);
    // mientras el aviso siga en pantalla, los repetidos no abren otro.
    const visibles = new Set();

    function esPaginaActual(pagina) {
        return window.location.pathname.replace(/\/$/, '').toLowerCase() === (pagina || '').toLowerCase();
    }

    function elemento(etiqueta, clase, texto) {
        const nodo = document.createElement(etiqueta);
        if (clase) nodo.className = clase;
        if (texto) nodo.textContent = texto;
        return nodo;
    }

    function mostrar(aviso) {
        const llave = `${aviso.tipoOperacion}|${aviso.referenciaId || ''}`;
        if (visibles.has(llave)) {
            return;
        }
        visibles.add(llave);

        const actual = esPaginaActual(aviso.pagina);
        const toast = elemento('div', 'toast');
        toast.setAttribute('role', 'status');
        toast.setAttribute('aria-live', 'polite');
        toast.setAttribute('aria-atomic', 'true');

        const encabezado = elemento('div', 'toast-header');
        encabezado.append(elemento('strong', 'me-auto', 'Aviso'));
        const fecha = new Date(aviso.fecha);
        encabezado.append(elemento('small', 'text-body-secondary', isNaN(fecha) ? '' : formatoHora.format(fecha)));
        const cerrar = elemento('button', 'btn-close');
        cerrar.type = 'button';
        cerrar.setAttribute('data-bs-dismiss', 'toast');
        cerrar.setAttribute('aria-label', 'Cerrar');
        encabezado.append(cerrar);

        const cuerpo = elemento('div', 'toast-body');
        cuerpo.append(elemento('div', '', aviso.texto));
        if (aviso.referenciaId) {
            cuerpo.append(elemento('div', 'small text-body-secondary', `Referencia: ${aviso.referenciaId}`));
        }

        const acciones = elemento('div', 'mt-2');
        if (actual) {
            const actualizar = elemento('button', 'btn btn-sm btn-primary', 'Actualizar');
            actualizar.type = 'button';
            actualizar.addEventListener('click', () => window.location.reload());
            acciones.append(actualizar);
        } else {
            const ver = elemento('a', 'btn btn-sm btn-outline-primary', 'Ver');
            ver.href = aviso.pagina;
            acciones.append(ver);
        }
        cuerpo.append(acciones);

        toast.append(encabezado, cuerpo);
        contenedor.append(toast);
        toast.addEventListener('hidden.bs.toast', () => {
            visibles.delete(llave);
            toast.remove();
        });
        bootstrap.Toast.getOrCreateInstance(toast, { delay: actual ? 15000 : 8000 }).show();
    }

    conexion.on('aviso', mostrar);

    async function iniciar() {
        try {
            await conexion.start();
        } catch {
            // La Web sigue funcionando sin avisos; se reintenta en silencio.
            setTimeout(iniciar, 15000);
        }
    }

    iniciar();
})();
