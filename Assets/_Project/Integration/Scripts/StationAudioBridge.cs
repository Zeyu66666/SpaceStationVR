using SpaceStationVR.MemberD;
using StarPatrol.UI;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;

namespace SpaceStationVR.Integration
{
    /// <summary>
    /// 运行时音效桥接器：连接成员 B 的插槽吸附/按钮按下事件与成员 D 的 StationAudioManager，
    /// 不侵入修改 B 或 D 的源码目录。
    /// </summary>
    [DisallowMultipleComponent]
    public class StationAudioBridge : MonoBehaviour
    {
        [SerializeField] private XRSocketInteractor[] sockets = new XRSocketInteractor[0];
        [SerializeField] private XRBaseInteractable[] buttons = new XRBaseInteractable[0];
        [SerializeField] private StationAudioManager audioManager;
        [SerializeField] private bool playAlertOnStart = true;

        private bool _subscribed;

        public void Bind(XRSocketInteractor[] socketList, XRBaseInteractable[] buttonList, StationAudioManager audio)
        {
            if (_subscribed)
            {
                Unsubscribe();
            }

            sockets = socketList ?? new XRSocketInteractor[0];
            buttons = buttonList ?? new XRBaseInteractable[0];
            audioManager = audio;

            if (isActiveAndEnabled)
            {
                Subscribe();
            }
        }

        private void OnEnable()
        {
            Subscribe();
        }

        private void OnDisable()
        {
            Unsubscribe();
        }

        private void Start()
        {
            var audio = ResolveAudio();
            if (playAlertOnStart && audio != null)
            {
                audio.HandleAlertOn();
            }
        }

        private void Subscribe()
        {
            if (_subscribed)
            {
                return;
            }

            if (sockets != null)
            {
                for (int i = 0; i < sockets.Length; i++)
                {
                    if (sockets[i] != null)
                    {
                        sockets[i].selectEntered.AddListener(OnSocketSelectEntered);
                    }
                }
            }

            if (buttons != null)
            {
                for (int i = 0; i < buttons.Length; i++)
                {
                    if (buttons[i] != null)
                    {
                        buttons[i].activated.AddListener(OnButtonActivated);
                    }
                }
            }

            _subscribed = true;
        }

        private void Unsubscribe()
        {
            if (!_subscribed)
            {
                return;
            }

            if (sockets != null)
            {
                for (int i = 0; i < sockets.Length; i++)
                {
                    if (sockets[i] != null)
                    {
                        sockets[i].selectEntered.RemoveListener(OnSocketSelectEntered);
                    }
                }
            }

            if (buttons != null)
            {
                for (int i = 0; i < buttons.Length; i++)
                {
                    if (buttons[i] != null)
                    {
                        buttons[i].activated.RemoveListener(OnButtonActivated);
                    }
                }
            }

            _subscribed = false;
        }

        private void OnSocketSelectEntered(SelectEnterEventArgs args)
        {
            var audio = ResolveAudio();
            if (audio == null || args == null)
            {
                return;
            }

            var socket = args.interactorObject as XRSocketInteractor;
            if (socket != null)
            {
                Transform anchor = socket.attachTransform != null ? socket.attachTransform : socket.transform;
                audio.PlaySocketSnapAtTransform(anchor);
            }
            else
            {
                audio.PlaySocketSnap();
            }
        }

        private void OnButtonActivated(ActivateEventArgs args)
        {
            var audio = ResolveAudio();
            if (audio == null)
            {
                return;
            }

            audio.PlayButtonClick();
        }

        private StationAudioManager ResolveAudio()
        {
            if (audioManager == null)
            {
                audioManager = StationAudioManager.Instance;
            }

            return audioManager;
        }
    }
}
