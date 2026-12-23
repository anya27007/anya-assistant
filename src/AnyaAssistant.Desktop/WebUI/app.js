// SPDX-License-Identifier: GPL-3.0-or-later

(async () => {
    'use strict';
    const A = window.Anya;
    const { $, navigate, notify } = A;
    const actions = {
        chat: () => navigate('chat'),
        voice: () => navigate('voice'),
        history: () => navigate('history'),
        settings: () => navigate('settings'),
        newChat: A.history.create,
        search: () => { navigate('history'); $('#search').focus(); },
        cancel: () => { A.voice.cancel(); navigate('chat'); },
        send: A.chat.send,
        activateVoice: A.voice.activate,
        hidden: A.voice.leave
    };

    if (A.offline) {
        $('#status').textContent = 'Предпросмотр без подключения к Desktop';
        $('#welcome').hidden = $('#offlineInfo').hidden = false;
        $('#welcome p').textContent = 'Откройте Anya Assistant Desktop для работы с чатами и настройками.';
        for (const selector of ['#compose','#new','#share','#pin','#create','#voice .stage','#panels'])
            $(selector).inert = true;
        return;
    }
    try {
        await A.refresh(true);
        await Promise.all([A.shortcuts.init(actions), A.tools.init()]);
        A.post('ready', A.nextId());
        if (A.session.state.startupWarning) notify(A.session.state.startupWarning);
    } catch (error) {
        $('#status').textContent = 'Не удалось загрузить настройки';
        notify(error.message);
    }
})();
