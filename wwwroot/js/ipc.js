/* Spojení s C# backendem. Jediné místo, které zná most Photina. */

window.AF = window.AF || {};

(function (AF) {
    'use strict';

    var handlers = new Map();
    var queue = [];

    function bridge() {
        if (window.external && typeof window.external.sendMessage === 'function') {
            return window.external;
        }
        return null;
    }

    function send(action, data) {
        var payload = JSON.stringify({ action: action, data: data === undefined ? null : data });
        var target = bridge();

        if (target) {
            target.sendMessage(payload);
            return;
        }

        // Při otevření v běžném prohlížeči (vývoj) jen zaznamenáme, co by se poslalo.
        queue.push(payload);
        console.info('[ipc] backend není dostupný:', payload);
    }

    function on(action, handler) {
        if (!handlers.has(action)) {
            handlers.set(action, []);
        }
        handlers.get(action).push(handler);
    }

    function dispatch(message) {
        var response;
        try {
            response = JSON.parse(message);
        } catch (error) {
            console.error('[ipc] neplatná zpráva:', message);
            return;
        }

        if (!response || !response.action) return;

        var list = handlers.get(response.action);
        if (!list) {
            if (response.success === false) {
                console.warn('[ipc] neobsloužená chyba:', response.action, response.error);
            }
            return;
        }

        list.forEach(function (handler) {
            try {
                handler(response.data, response);
            } catch (error) {
                console.error('[ipc] chyba v obsluze ' + response.action, error);
            }
        });
    }

    function connect() {
        var target = bridge();
        if (target && typeof target.receiveMessage === 'function') {
            target.receiveMessage(dispatch);
        }
    }

    connect();

    AF.ipc = { send: send, on: on, connect: connect };
})(window.AF);
