import {useEffect, useMemo, useRef, useState} from "react"
import {Button} from "@/components/ui/button.tsx"
import {Card, CardContent, CardDescription, CardHeader, CardTitle} from "@/components/ui/card.tsx"
import {Input} from "@/components/ui/input.tsx"
import {Label} from "@/components/ui/label.tsx"
import {Select, SelectContent, SelectItem, SelectTrigger, SelectValue} from "@/components/ui/select.tsx"
import {Badge} from "@/components/ui/badge.tsx"
import {ArrowLeft, Bold, Calendar, Clock, Copy, EyeOff, FileText, Globe, Italic, Link2, Loader2, Plus, Power, PowerOff, Save, Settings, SmilePlus, Trash2, X, Youtube,} from "lucide-react"
import {Checkbox} from "@/components/ui/checkbox.tsx"
import {Separator} from "@/components/ui/separator.tsx"
import {toast} from "sonner"
import {
    useDeleteApiV1ScheduleId,
    useGetApiV1Schedule,
    usePatchApiV1ScheduleIdStatus, usePutApiV1ScheduleId,
} from "@/api/endpoints/schedule/schedule.ts"
import {useGetApiV1Day, usePatchApiV1DayTime} from "@/api/endpoints/day/day.ts"
import type {DayOfWeek, ScheduleReactionMode, ScheduleResponse} from "@/api/endpoints/tgPosterAPI.schemas.ts"
import {Switch} from "@/components/ui/switch.tsx"
import {Textarea} from "@/components/ui/textarea.tsx"
import {Popover, PopoverContent, PopoverTrigger} from "@/components/ui/popover.tsx"
import {Tabs, TabsContent, TabsList, TabsTrigger} from "@/components/ui/tabs.tsx"
import {
    Dialog,
    DialogContent,
    DialogDescription,
    DialogFooter,
    DialogHeader,
    DialogTitle,
} from "@/components/ui/dialog.tsx"
import {EditIiComponent} from "@/pages/edit-ii-component.tsx";
import {usePutApiV1MessageScheduleIdTimes} from "@/api/endpoints/message/message.ts";
import {convertLocalToIsoTime, convertUtcTimeToLocalTime, formatDateTimeInTimeZone} from "@/utils/convertLocalToIsoTime.tsx"
import {TimeZoneSelect} from "@/components/schedule/time-zone-select.tsx"
import {formatTimeZoneLabel} from "@/utils/timezones.ts"
import {CreateScheduleComponent} from "@/pages/schedulepage/create-schedule-component.tsx";
import {useGetApiV1Youtube} from "@/api/endpoints/you-tube-account/you-tube-account.ts";
import {useGetApiV1TelegramBot} from "@/api/endpoints/telegram-bot/telegram-bot.ts";
import {ScheduleCrossPostSection} from "@/components/cross-post/schedule-cross-post-section.tsx";
import {ScheduleReactionsCard} from "@/components/schedule/schedule-reactions-card.tsx";
import {ScheduleTranslationCard} from "@/components/schedule/schedule-translation-card.tsx";
import {formatScheduleReactionSummary} from "@/utils/telegram-reactions.ts";


interface NewTimeSlot {
    time: string
}

interface IntervalTimeSlot {
    startTime: string
    endTime: string
    intervalMinutes: number
}

interface ScheduleDay {
    dayOfWeek: DayOfWeek
    timePostings?: string[] | null
}

const DAYS_ORDER: DayOfWeek[] = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday']
export const DAY_NAMES: Record<string, string> = {
    'Monday': "Понедельник",
    'Tuesday': "Вторник",
    'Wednesday': "Среда",
    'Thursday': "Четверг",
    'Friday': "Пятница",
    'Saturday': "Суббота",
    'Sunday': "Воскресенье",
};

const DEFAULT_NEW_TIME_SLOT: NewTimeSlot = {
    time: "09:00",
}

const DEFAULT_INTERVAL_TIME_SLOT: IntervalTimeSlot = {
    startTime: "09:00",
    endTime: "22:00",
    intervalMinutes: 120,
}

export function SchedulePage() {
    const {data: schedulesData, isLoading: schedulesLoading, refetch: refetchSchedules} = useGetApiV1Schedule();
    const schedules = schedulesData?.items ?? [];


    const {mutate: deleteScheduleMutate, isPending: deleteSchedulePending} = useDeleteApiV1ScheduleId({
        mutation: {
            onSuccess: () => {
                refetchSchedules();
                toast.success("Расписание удалено");
            },
            onError: () => {
                toast.error("Не удалось удалить расписание");
            },
        },
    });

    const {mutate: toggleActiveMutate, isPending: toggleActivePending} = usePatchApiV1ScheduleIdStatus({
        mutation: {
            onSuccess: () => {
                refetchSchedules();
            },
            onError: () => {
                toast.error("Не удалось изменить статус расписания");
            },
        },
    });

    const {mutate: updateTimeMutate, isPending: updateTimePending} = usePatchApiV1DayTime({
        mutation: {
            onSuccess: () => {
                refetchDays();
            },
            onError: () => {
                toast.error("Не удалось обновить время");
            },
        },
    });

    const {data: youtubeAccountsData, isLoading: youtubeLoading} = useGetApiV1Youtube();
    const youtubeAccounts = youtubeAccountsData?.items ?? [];

    const {data: botsData, isLoading: botsLoading} = useGetApiV1TelegramBot();
    const telegramBots = botsData?.items ?? [];

    const {mutate: updateScheduleMutate, isPending: updateSchedulePending} = usePutApiV1ScheduleId({
        mutation: {
            onSuccess: () => {
                toast.success("Расписание обновлено");
            },
            onError: () => {
                toast.error("Не удалось обновить расписание");
            },
        },
    });

    const [isEditDialogOpen, setIsEditDialogOpen] = useState(false)

    const [editingSchedule, setEditingSchedule] = useState<ScheduleResponse | null>(null)

    const [timeMode, setTimeMode] = useState<"single" | "interval">("single")
    const [newTimeSlot, setNewTimeSlot] = useState<NewTimeSlot>({...DEFAULT_NEW_TIME_SLOT})
    const [intervalTimeSlot, setIntervalTimeSlot] = useState<IntervalTimeSlot>({...DEFAULT_INTERVAL_TIME_SLOT})
    const [popoverOpenForDay, setPopoverOpenForDay] = useState<DayOfWeek | null>(null)
    const [copyFromDay, setCopyFromDay] = useState<DayOfWeek | null>(null)
    const [copyTargetDays, setCopyTargetDays] = useState<DayOfWeek[]>([])
    const [signatureDraft, setSignatureDraft] = useState("")
    const [timeJitterDraft, setTimeJitterDraft] = useState("0")
    const signatureRef = useRef<HTMLTextAreaElement>(null)

    const {
        data: scheduleDaysData,
        refetch: refetchDays,
        isFetching: daysFetching,
    } = useGetApiV1Day(
        {scheduleId: editingSchedule?.id || ""},
        {query: {enabled: !!editingSchedule?.id}},
    )

    const scheduleDays = useMemo<ScheduleDay[]>(() => {
        const daysItems = scheduleDaysData?.items;
        if (!Array.isArray(daysItems)) {
            return [];
        }
        return daysItems.map(day => {
            const localTimePostings = day.timePostings
                ?.slice()
                .sort()
                .map(utcTime => convertUtcTimeToLocalTime(utcTime, editingSchedule?.timeZoneId));
            return {
                ...day,
                timePostings: localTimePostings
            };
        });
    }, [scheduleDaysData, editingSchedule?.timeZoneId]);

    useEffect(() => {
        if (!isEditDialogOpen) {
            setEditingSchedule(null)
            resetTimeInputs()
        }
    }, [isEditDialogOpen])

    useEffect(() => {
        setSignatureDraft(editingSchedule?.signatureFooter ?? "")
        setTimeJitterDraft(String(editingSchedule?.timeJitterMinutes ?? 0))
    }, [editingSchedule?.id])


    const resetTimeInputs = () => {
        setPopoverOpenForDay(null)
        setTimeMode("single")
        setNewTimeSlot({...DEFAULT_NEW_TIME_SLOT})
        setIntervalTimeSlot({...DEFAULT_INTERVAL_TIME_SLOT})
    }

    const getTimesForDay = (dayOfWeek: DayOfWeek) => {
        return scheduleDays.find((day) => day.dayOfWeek === dayOfWeek)?.timePostings ?? []
    }


    const {mutate: updateTimeMessagesMutate, isPending: updateTimeMessagesPending} = usePutApiV1MessageScheduleIdTimes({
        mutation: {
            onSuccess: () => {
                toast.success("Успех", {description: `Обновлено время`})
            },
            onError: (error) => {
                toast("Ошибка", {description: error.title || "Не удалось обновить время",})
            },
        },
    })

    const handleUpdateMessages = (scheduleId: string) => {
        updateTimeMessagesMutate({
            scheduleId: scheduleId,
        })
    }

    const handleDeleteSchedule = (scheduleId: string) => {
        deleteScheduleMutate({id: scheduleId})
    }

    const handleToggleActive = (scheduleId: string, currentStatus: boolean) => {
        toggleActiveMutate(
            {id: scheduleId},
            {
                onSuccess: () => {
                    toast.success(`Расписание ${currentStatus ? "деактивировано" : "активировано"}`)
                }
            }
        )
    }

    const openEditDialog = (schedule: ScheduleResponse) => {
        setEditingSchedule(schedule)
        resetTimeInputs()
        setIsEditDialogOpen(true)
    }

    const addTimeToDay = (dayOfWeek: DayOfWeek) => {
        if (!editingSchedule) return

        const existingDay = scheduleDays.find((day) => day.dayOfWeek === dayOfWeek)
        const currentTimes = existingDay?.timePostings || []

        if (timeMode === "single") {
            const time = newTimeSlot.time
            const allTimes = [...currentTimes, time]?.map(t => convertLocalToIsoTime(t, editingSchedule.timeZoneId))
            updateTimeMutate(
                {
                    data: {
                        scheduleId: editingSchedule.id,
                        dayOfWeek,
                        times: allTimes,
                    },
                },
                {
                    onSuccess: () => {
                        resetTimeInputs()
                        toast.success("Время добавлено")
                    }
                }
            )
        } else {
            const [sh, sm] = intervalTimeSlot.startTime.split(":")
            const [eh, em] = intervalTimeSlot.endTime.split(":")
            const startMinutes = Number.parseInt(sh) * 60 + Number.parseInt(sm)
            const endMinutes = Number.parseInt(eh) * 60 + Number.parseInt(em)

            if (intervalTimeSlot.intervalMinutes <= 0) {
                toast.error("Интервал должен быть больше нуля")
                return
            }

            if (endMinutes < startMinutes) {
                toast.error("Окончание интервала должно быть позже начала")
                return
            }

            const generatedTimes: string[] = []
            for (let minutes = startMinutes; minutes <= endMinutes; minutes += intervalTimeSlot.intervalMinutes) {
                const hours = Math.floor(minutes / 60)
                    .toString()
                    .padStart(2, "0")
                const mins = (minutes % 60).toString().padStart(2, "0")
                generatedTimes.push(`${hours}:${mins}`)
            }
            const allTimes = [...currentTimes, ...generatedTimes]?.map(t => convertLocalToIsoTime(t, editingSchedule.timeZoneId))

            updateTimeMutate(
                {
                    data: {
                        scheduleId: editingSchedule.id,
                        dayOfWeek,
                        times: allTimes,
                    },
                },
                {
                    onSuccess: () => {
                        resetTimeInputs()
                        toast.success("Время добавлено")
                    }
                }
            )
        }
    }
    const removeAllTimeFromDay = (dayOfWeek: DayOfWeek) => {
        if (!editingSchedule) return

        const existingDay = scheduleDays.find((day) => day.dayOfWeek === dayOfWeek)
        if (!existingDay) return

        updateTimeMutate(
            {
                data: {
                    scheduleId: editingSchedule.id,
                    dayOfWeek,
                    times: [],
                },
            },
            {
                onSuccess: () => {
                    toast.success("Время удалено")
                }
            }
        )
    }
    const copyTimesToDays = () => {
        if (!editingSchedule || !copyFromDay || copyTargetDays.length === 0) return

        const sourceTimes = getTimesForDay(copyFromDay)
        if (sourceTimes.length === 0) return

        const utcTimes = sourceTimes.map(time => convertLocalToIsoTime(time, editingSchedule.timeZoneId))

        let completed = 0
        for (const targetDay of copyTargetDays) {
            updateTimeMutate(
                {
                    data: {
                        scheduleId: editingSchedule.id,
                        dayOfWeek: targetDay,
                        times: utcTimes,
                    },
                },
                {
                    onSuccess: () => {
                        completed++
                        if (completed === copyTargetDays.length) {
                            toast.success(`Время скопировано на ${copyTargetDays.length} дн.`)
                            setCopyFromDay(null)
                            setCopyTargetDays([])
                        }
                    },
                }
            )
        }
    }

    const toggleCopyTargetDay = (day: DayOfWeek) => {
        setCopyTargetDays(prev =>
            prev.includes(day) ? prev.filter(d => d !== day) : [...prev, day]
        )
    }

    const removeTimeFromDay = (dayOfWeek: DayOfWeek, timeToRemove: string) => {
        if (!editingSchedule) return

        const existingDay = scheduleDays.find((day) => day.dayOfWeek === dayOfWeek)
        if (!existingDay) return

        const updatedTimes = (existingDay.timePostings || []).filter((time) => time !== timeToRemove)
            .map(time => convertLocalToIsoTime(time, editingSchedule.timeZoneId))

        updateTimeMutate(
            {
                data: {
                    scheduleId: editingSchedule.id,
                    dayOfWeek,
                    times: updatedTimes,
                },
            },
            {
                onSuccess: () => {
                    toast.success("Время удалено")
                }
            }
        )
    }

    function updateYouTube(id: string, newValue: string|null) {
        updateScheduleMutate({
            id: id,
            data: { youTubeAccountId: newValue }
        });
    }

    function updateTelegramBot(id: string, botId: string) {
        updateScheduleMutate(
            {
                id: id,
                data: { telegramBotId: botId },
            },
            {
                onSuccess: () => {
                    refetchSchedules();
                    const bot = telegramBots.find(b => b.id === botId);
                    setEditingSchedule(prev => prev ? {
                        ...prev,
                        telegramBotId: botId,
                        botName: bot?.name || prev.botName,
                    } : null);
                },
            }
        );
    }

    function updateSignatureEnabled(id: string, enabled: boolean) {
        updateScheduleMutate(
            {
                id: id,
                data: {signatureEnabled: enabled},
            },
            {
                onSuccess: () => {
                    refetchSchedules();
                    setEditingSchedule(prev => prev ? {...prev, signatureEnabled: enabled} : null);
                },
            }
        );
    }

    function insertSignatureMarkup(before: string, after: string, placeholder: string) {
        const textarea = signatureRef.current
        const start = textarea?.selectionStart ?? signatureDraft.length
        const end = textarea?.selectionEnd ?? signatureDraft.length
        const selected = signatureDraft.slice(start, end) || placeholder
        setSignatureDraft(signatureDraft.slice(0, start) + before + selected + after + signatureDraft.slice(end))

        requestAnimationFrame(() => {
            textarea?.focus()
            textarea?.setSelectionRange(start + before.length, start + before.length + selected.length)
        })
    }

    function saveSignature(id: string) {
        const footer = signatureDraft.trim();
        updateScheduleMutate(
            {
                id: id,
                data: {signatureFooter: footer},
            },
            {
                onSuccess: () => {
                    toast.success("Подпись сохранена");
                    refetchSchedules();
                    setEditingSchedule(prev => prev ? {...prev, signatureFooter: footer || null} : null);
                },
            }
        );
    }

    function saveTimeJitter(id: string) {
        const trimmed = timeJitterDraft.trim();
        const parsed = Number(trimmed);
        if (trimmed === "" || !Number.isInteger(parsed) || parsed < 0 || parsed > 60) {
            toast.error("Разброс должен быть от 0 до 60 минут");
            return;
        }

        updateScheduleMutate(
            {
                id: id,
                data: {
                    timeJitterMinutes: parsed,
                    youTubeAccountId: editingSchedule?.youTubeAccountId ?? null,
                },
            },
            {
                onSuccess: () => {
                    toast.success(parsed === 0 ? "Сдвиг времени выключен" : `Сдвиг времени сохранён: ±${parsed} мин`);
                    refetchSchedules();
                    setEditingSchedule(prev => prev ? {...prev, timeJitterMinutes: parsed} : null);
                },
            }
        );
    }

    function updateTimeZone(id: string, timeZoneId: string) {
        updateScheduleMutate(
            {
                id: id,
                data: {
                    timeZoneId,
                    youTubeAccountId: editingSchedule?.youTubeAccountId ?? null,
                },
            },
            {
                onSuccess: () => {
                    toast.success(`Часовой пояс: ${formatTimeZoneLabel(timeZoneId)}`);
                    refetchSchedules();
                    setEditingSchedule(prev => prev ? {...prev, timeZoneId} : null);
                },
            }
        );
    }

    function saveReactions(
        id: string,
        reactionMode: ScheduleReactionMode,
        reactionEmojis: string[],
    ) {
        updateScheduleMutate(
            {
                id,
                data: {
                    reactionMode,
                    reactionEmojis,
                    youTubeAccountId: editingSchedule?.youTubeAccountId ?? null,
                },
            },
            {
                onSuccess: () => {
                    toast.success("Настройки реакций сохранены");
                    refetchSchedules();
                    setEditingSchedule(prev =>
                        prev ? {...prev, reactionMode, reactionEmojis} : null
                    );
                },
            }
        );
    }

    return (
        <div className="space-y-6">
            <header className="flex flex-wrap items-center justify-between gap-3">
                <div>
                    <h1 className="text-2xl font-bold tracking-tight">Расписания</h1>
                    <p className="text-sm text-muted-foreground mt-1">Управление расписаниями постинга в Telegram</p>
                </div>
                <CreateScheduleComponent/>
            </header>

            {schedulesLoading ? (
                <div className="flex items-center justify-center py-12">
                    <Loader2 className="h-8 w-8 animate-spin"/>
                </div>
            ) : schedules.length === 0 ? (
                <div className="text-center py-12 border border-dashed rounded-lg">
                    <Calendar className="h-12 w-12 mx-auto text-muted-foreground mb-4"/>
                    <h3 className="text-lg font-medium mb-2">Нет расписаний</h3>
                    <p className="text-muted-foreground mb-4">Создайте первое расписание для начала работы</p>
                    <CreateScheduleComponent/>
                </div>
            ) : (
                <div className="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-3 gap-6">
                    {schedules.map((schedule) => (
                        <Card key={schedule.id} className="hover:shadow-md transition-shadow">
                            <CardHeader className="pb-3">
                                <div className="flex items-start justify-between">
                                    <div className="flex-1">
                                        <div className="flex items-center gap-2 mb-1">
                                            <CardTitle className="text-lg">{schedule.name}</CardTitle>
                                            <Badge variant={schedule.isActive ? "default" : "secondary"}
                                                   className="text-xs">
                                                {schedule.isActive ? (
                                                    <>
                                                        <Power className="h-3 w-3 mr-1"/>
                                                        Активно
                                                    </>
                                                ) : (
                                                    <>
                                                        <PowerOff className="h-3 w-3 mr-1"/>
                                                        Неактивно
                                                    </>
                                                )}
                                            </Badge>
                                            <Badge
                                                variant={schedule.youTubeAccountId ? "default" : "outline"}
                                                className="text-xs"
                                            >
                                                <Youtube className="h-3 w-3 mr-1"/>
                                                YouTube
                                            </Badge>
                                        </div>
                                        <CardDescription className="mt-1">Канал: {schedule.channelName}</CardDescription>
                                        <CardDescription className="mt-1">Бот: {schedule.botName}</CardDescription>
                                    </div>
                                    <Switch
                                        checked={schedule.isActive}
                                        onCheckedChange={() => handleToggleActive(schedule.id, schedule.isActive)}
                                        disabled={toggleActivePending}
                                    />
                                </div>
                            </CardHeader>
                            <CardContent className="space-y-4">
                                <div className="flex items-center justify-between text-sm">
                                    <span className="text-muted-foreground">Статус:</span>
                                    <span className={schedule.isActive ? "text-green-600" : "text-gray-500"}>
                    {schedule.isActive ? "Работает" : "Остановлено"}
                  </span>
                                </div>

                                <div className="flex items-center justify-between text-sm">
                                    <span className="text-muted-foreground flex items-center gap-1">
                                        <FileText className="h-3.5 w-3.5"/>
                                        Постов:
                                    </span>
                                    <Badge variant="secondary">{schedule.postCount}</Badge>
                                </div>

                                <div className="flex items-center justify-between text-sm">
                                    <span className="text-muted-foreground flex items-center gap-1">
                                        <Clock className="h-3.5 w-3.5"/>
                                        В очереди:
                                    </span>
                                    <Badge variant="outline">{schedule.pendingPostCount}</Badge>
                                </div>

                                {schedule.lastPostDate && (
                                    <div className="flex items-center justify-between text-sm">
                                        <span className="text-muted-foreground flex items-center gap-1">
                                            <Calendar className="h-3.5 w-3.5"/>
                                            Последний пост:
                                        </span>
                                        <span>{formatDateTimeInTimeZone(schedule.lastPostDate, schedule.timeZoneId)}</span>
                                    </div>
                                )}

                                <div className="flex items-center justify-between text-sm">
                                    <span className="text-muted-foreground flex items-center gap-1">
                                        <Globe className="h-3.5 w-3.5"/>
                                        Часовой пояс:
                                    </span>
                                    <span>{formatTimeZoneLabel(schedule.timeZoneId)}</span>
                                </div>

                                {schedule.timeJitterMinutes > 0 && (
                                    <div className="flex items-center justify-between text-sm">
                                        <span className="text-muted-foreground flex items-center gap-1">
                                            <Clock className="h-3.5 w-3.5"/>
                                            Разброс времени:
                                        </span>
                                        <span>±{schedule.timeJitterMinutes} мин</span>
                                    </div>
                                )}

                                {schedule.reactionMode !== "Off" && (
                                    <div className="flex items-center justify-between text-sm">
                                        <span className="text-muted-foreground flex items-center gap-1">
                                            <SmilePlus className="h-3.5 w-3.5"/>
                                            Реакция:
                                        </span>
                                        <span>
                                            {formatScheduleReactionSummary(
                                                schedule.reactionMode,
                                                schedule.reactionEmojis,
                                            )}
                                        </span>
                                    </div>
                                )}

                                <div className="space-y-2">
                                    <span className="text-sm text-muted-foreground">Активные дни:</span>
                                    <div className="flex flex-wrap gap-1">
                                        {DAYS_ORDER.map((dayOfWeek) => (
                                            <Badge
                                                key={`${schedule.id}-${dayOfWeek}`}
                                                variant="outline"
                                                className="text-xs"
                                            >
                                                {(DAY_NAMES[dayOfWeek] ?? "??").slice(0, 2)}
                                            </Badge>
                                        ))}
                                    </div>
                                </div>

                                <Separator/>

                                <div className="flex items-center justify-between">
                                    <div className="flex gap-2">
                                        <EditIiComponent scheduleId={schedule.id} openRouterId={schedule.openRouterId}
                                                         promptId={schedule.promptId}/>
                                        <Button
                                            variant="outline"
                                            size="sm"
                                            onClick={() => openEditDialog(schedule)}
                                        >
                                            <Settings className="h-4 w-4"/>
                                        </Button>
                                        <Button
                                            variant="outline"
                                            size="sm"
                                            onClick={() => handleDeleteSchedule(schedule.id)}
                                            disabled={deleteSchedulePending}
                                        >
                                            {deleteSchedulePending ? (
                                                <Loader2 className="h-4 w-4 animate-spin"/>
                                            ) : (
                                                <Trash2 className="h-4 w-4"/>
                                            )}
                                        </Button>
                                    </div>
                                </div>
                            </CardContent>
                        </Card>
                    ))}
                </div>
            )}

            <Dialog open={isEditDialogOpen} onOpenChange={setIsEditDialogOpen}>
                <DialogContent className="max-w-4xl">
                    <DialogHeader className="space-y-1.5">
                        <div className="flex items-center gap-3">
                            <Button variant="outline" size="icon" onClick={() => setIsEditDialogOpen(false)}>
                                <ArrowLeft className="h-4 w-4"/>
                            </Button>
                            <div className="text-left">
                                <DialogTitle className="text-2xl font-bold leading-tight">
                                    {editingSchedule?.name ?? "Расписание"}
                                </DialogTitle>
                                <DialogDescription>
                                    {editingSchedule?.channelName || "Канал не указан"}
                                </DialogDescription>
                            </div>
                        </div>
                    </DialogHeader>

                    {editingSchedule ? (
                        <div className="space-y-6 max-h-[70vh] overflow-y-auto pr-1">
                            <div className="flex items-center justify-between rounded-lg border p-4">
                                <div className="flex items-center gap-3">
                                    <Badge variant={editingSchedule.isActive ? "default" : "secondary"}>
                                        {editingSchedule.isActive ? (
                                            <>
                                                <Power className="h-3 w-3 mr-1"/>
                                                Активно
                                            </>
                                        ) : (
                                            <>
                                                <PowerOff className="h-3 w-3 mr-1"/>
                                                Неактивно
                                            </>
                                        )}
                                    </Badge>
                                </div>
                                <div className="flex items-center gap-2">
                                    <Label htmlFor="edit-schedule-active" className="text-sm">Активность</Label>
                                    <Switch
                                        id="edit-schedule-active"
                                        checked={editingSchedule.isActive}
                                        onCheckedChange={() => handleToggleActive(editingSchedule.id, editingSchedule.isActive)}
                                        disabled={toggleActivePending}
                                    />
                                </div>
                            </div>

                            <div className="flex items-center justify-between rounded-lg border p-4">
                                <div className="flex items-center gap-2 w-full">
                                    <Label htmlFor="edit-schedule-youtube" className="text-sm min-w-fit">YouTube
                                        Аккаунт</Label>
                                    <Select
                                        value={editingSchedule.youTubeAccountId || "none"}
                                        onValueChange={(value) => {
                                            const newValue = value === "none" ? undefined : value;
                                        updateYouTube(editingSchedule?.id, newValue??null)
                                            setEditingSchedule(prev => prev ? {
                                                ...prev,
                                                youTubeAccountId: newValue || null
                                            } : null);
                                        }}
                                        disabled={youtubeLoading || updateSchedulePending}
                                    >
                                        <SelectTrigger className="w-full">
                                            <SelectValue placeholder="Выберите аккаунт"/>
                                        </SelectTrigger>
                                        <SelectContent>
                                            <SelectItem value="none">Не выбрано</SelectItem>
                                            {youtubeAccounts.map((account) => (
                                                <SelectItem key={account.id} value={account.id}>
                                                    {account.name}
                                                </SelectItem>
                                            ))}
                                        </SelectContent>
                                    </Select>
                                </div>
                            </div>

                            <div className="flex items-center justify-between rounded-lg border p-4">
                                <div className="flex items-center gap-2 w-full">
                                    <Label htmlFor="edit-schedule-bot" className="text-sm min-w-fit">Telegram
                                        Бот</Label>
                                    <Select
                                        value={editingSchedule.telegramBotId}
                                        onValueChange={(value) => {
                                            updateTelegramBot(editingSchedule.id, value);
                                        }}
                                        disabled={botsLoading || updateSchedulePending}
                                    >
                                        <SelectTrigger className="w-full">
                                            <SelectValue placeholder="Выберите бота"/>
                                        </SelectTrigger>
                                        <SelectContent>
                                            {telegramBots.map((bot) => (
                                                <SelectItem key={bot.id} value={bot.id}>
                                                    {bot.name || `Бот ${bot.id}`}
                                                </SelectItem>
                                            ))}
                                        </SelectContent>
                                    </Select>
                                </div>
                            </div>

                            <div className="flex items-center justify-between rounded-lg border p-4">
                                <div className="flex items-center gap-2 w-full">
                                    <Label htmlFor="edit-schedule-timezone" className="text-sm min-w-fit">Часовой
                                        пояс</Label>
                                    <TimeZoneSelect
                                        id="edit-schedule-timezone"
                                        value={editingSchedule.timeZoneId}
                                        onValueChange={(value) => updateTimeZone(editingSchedule.id, value)}
                                        disabled={updateSchedulePending}
                                        className="w-full"
                                    />
                                </div>
                            </div>

                            <ScheduleCrossPostSection scheduleId={editingSchedule.id}/>

                            <ScheduleTranslationCard
                                key={editingSchedule.id}
                                schedule={editingSchedule}
                                isSaving={updateSchedulePending}
                                onSave={(translationLanguage, translationSeparator) => updateScheduleMutate({
                                    id: editingSchedule.id,
                                    data: {translationLanguage, translationSeparator, youTubeAccountId: editingSchedule.youTubeAccountId ?? null},
                                }, {
                                    onSuccess: () => {
                                        refetchSchedules()
                                        setEditingSchedule(prev => prev?.id === editingSchedule.id
                                            ? {...prev, translationLanguage, translationSeparator}
                                            : prev)
                                    },
                                })}
                            />

                            <Card>
                                <CardHeader>
                                    <CardTitle className="flex items-center gap-2">
                                        <FileText className="h-5 w-5"/>
                                        Подпись постов
                                    </CardTitle>
                                    <CardDescription>
                                        Добавляется снизу к каждому посту этого расписания в момент отправки
                                    </CardDescription>
                                </CardHeader>
                                <CardContent className="space-y-4">
                                    <div className="flex items-center justify-between rounded-lg border p-4">
                                        <Label htmlFor="edit-schedule-signature-enabled" className="text-sm">
                                            Добавлять подпись к постам
                                        </Label>
                                        <Switch
                                            id="edit-schedule-signature-enabled"
                                            checked={editingSchedule.signatureEnabled}
                                            onCheckedChange={(checked) => updateSignatureEnabled(editingSchedule.id, checked)}
                                            disabled={updateSchedulePending}
                                        />
                                    </div>

                                    <div className="space-y-2">
                                        <Label htmlFor="edit-schedule-signature">Текст подписи</Label>

                                        <div className="flex flex-wrap gap-2">
                                            <Button
                                                type="button"
                                                variant="secondary"
                                                size="sm"
                                                onClick={() => insertSignatureMarkup(
                                                    `<a href="https://t.me/${editingSchedule.channelName.replace(/^@/, "")}">`,
                                                    "</a>",
                                                    "Подписаться на канал",
                                                )}
                                            >
                                                <Link2 className="h-3.5 w-3.5 mr-1"/>
                                                Ссылка на этот канал
                                            </Button>
                                            <Button
                                                type="button"
                                                variant="outline"
                                                size="sm"
                                                onClick={() => insertSignatureMarkup('<a href="https://">', "</a>", "текст ссылки")}
                                            >
                                                <Link2 className="h-3.5 w-3.5 mr-1"/>
                                                Ссылка
                                            </Button>
                                            <Button type="button" variant="outline" size="sm"
                                                    onClick={() => insertSignatureMarkup("<b>", "</b>", "жирный")}>
                                                <Bold className="h-3.5 w-3.5"/>
                                            </Button>
                                            <Button type="button" variant="outline" size="sm"
                                                    onClick={() => insertSignatureMarkup("<i>", "</i>", "курсив")}>
                                                <Italic className="h-3.5 w-3.5"/>
                                            </Button>
                                            <Button type="button" variant="outline" size="sm"
                                                    onClick={() => insertSignatureMarkup("<tg-spoiler>", "</tg-spoiler>", "спойлер")}>
                                                <EyeOff className="h-3.5 w-3.5"/>
                                            </Button>
                                        </div>

                                        <Textarea
                                            id="edit-schedule-signature"
                                            ref={signatureRef}
                                            value={signatureDraft}
                                            onChange={(e) => setSignatureDraft(e.target.value)}
                                            placeholder={'<a href="https://t.me/mychannel">Подписаться на канал</a>'}
                                            maxLength={1024}
                                            rows={4}
                                        />
                                        <p className="text-xs text-muted-foreground">
                                            Кнопки вставляют разметку в место курсора и оборачивают выделенный текст.
                                            Ссылка пишется как
                                            {" "}
                                            <code
                                                className="rounded bg-muted px-1 py-0.5">{'<a href="https://t.me/канал">текст</a>'}</code>
                                            {" "}
                                            — в канале будет виден только текст. Допустимы теги b, i, u, s, a, code,
                                            pre, span, tg-spoiler, blockquote, и все они должны быть закрыты. Если пост
                                            без автоперевода не помещается вместе с подписью, его текст сокращается.
                                        </p>
                                        <p className="text-xs text-muted-foreground">
                                            Символы {"<"} и {"&"} вне тегов нужно писать как
                                            {" "}
                                            <code className="rounded bg-muted px-1 py-0.5">&amp;lt;</code>
                                            {" "}и{" "}
                                            <code className="rounded bg-muted px-1 py-0.5">&amp;amp;</code>
                                            {" "}— иначе Telegram не примет пост.
                                        </p>
                                    </div>

                                    <div className="flex justify-end">
                                        <Button
                                            onClick={() => saveSignature(editingSchedule.id)}
                                            disabled={updateSchedulePending || signatureDraft.trim() === (editingSchedule.signatureFooter ?? "")}
                                        >
                                            <Save className="h-4 w-4 mr-2"/>
                                            Сохранить подпись
                                        </Button>
                                    </div>
                                </CardContent>
                            </Card>

                            <ScheduleReactionsCard
                                schedule={editingSchedule}
                                isSaving={updateSchedulePending}
                                onSave={(mode, emojis) => saveReactions(editingSchedule.id, mode, emojis)}
                            />

                            <Card>
                                <CardHeader>
                                    <CardTitle className="flex items-center gap-2">
                                        <Clock className="h-5 w-5"/>
                                        Настройка времени отправки
                                    </CardTitle>
                                    <CardDescription>
                                        Настройте время отправки сообщений для каждого дня недели
                                    </CardDescription>
                                </CardHeader>

                                <CardContent className="space-y-6">
                                    <div className="space-y-3">
                                        <div className="flex flex-wrap items-center justify-between gap-3">
                                            <div className="space-y-1">
                                                <Label htmlFor="edit-schedule-time-jitter" className="text-sm font-medium">
                                                    Случайный сдвиг времени (± минут)
                                                </Label>
                                                <p className="text-xs text-muted-foreground">
                                                    Применяется к новым постам и при нажатии «Обновить время сообщений». Соседние слоты не перекрываются.
                                                </p>
                                            </div>
                                            <div className="flex items-center gap-2">
                                                <Input
                                                    id="edit-schedule-time-jitter"
                                                    type="number"
                                                    min={0}
                                                    max={60}
                                                    value={timeJitterDraft}
                                                    onChange={(e) => setTimeJitterDraft(e.target.value)}
                                                    className="w-24"
                                                    disabled={updateSchedulePending}
                                                />
                                                <Button
                                                    type="button"
                                                    size="sm"
                                                    onClick={() => saveTimeJitter(editingSchedule.id)}
                                                    disabled={
                                                        updateSchedulePending
                                                        || timeJitterDraft.trim() === String(editingSchedule.timeJitterMinutes)
                                                    }
                                                >
                                                    <Save className="h-4 w-4 mr-2"/>
                                                    Сохранить
                                                </Button>
                                            </div>
                                        </div>
                                        <div className="flex flex-wrap gap-2">
                                            {[0, 5, 10, 15, 30].map((preset) => (
                                                <Button
                                                    key={preset}
                                                    type="button"
                                                    variant={timeJitterDraft.trim() === String(preset) ? "default" : "outline"}
                                                    size="sm"
                                                    onClick={() => setTimeJitterDraft(String(preset))}
                                                    disabled={updateSchedulePending}
                                                >
                                                    {preset === 0 ? "Выкл" : `±${preset} мин`}
                                                </Button>
                                            ))}
                                        </div>
                                    </div>

                                    <Separator/>

                                    {daysFetching && !scheduleDays.length ? (
                                        <div className="flex items-center gap-2 text-muted-foreground">
                                            <Loader2 className="h-4 w-4 animate-spin"/>
                                            Загрузка расписания по дням...
                                        </div>
                                    ) : (
                                        DAYS_ORDER.map((dayOfWeek, index) => (
                                            <div key={dayOfWeek} className="space-y-3">
                                                <div className="flex items-center justify-between">
                                                    <Label className="text-base font-medium">
                                                        {DAY_NAMES[dayOfWeek] ?? "Неизвестный день"}
                                                    </Label>
                                                    <div className="flex items-center gap-2">
                                                        <Button variant="outline" size="sm"
                                                            onClick={() => removeAllTimeFromDay(dayOfWeek)}>
                                                            Стереть
                                                        </Button>
                                                        {getTimesForDay(dayOfWeek).length > 0 && (
                                                            <Popover
                                                                open={copyFromDay === dayOfWeek}
                                                                onOpenChange={(isOpen) => {
                                                                    setCopyFromDay(isOpen ? dayOfWeek : null)
                                                                    if (!isOpen) setCopyTargetDays([])
                                                                }}
                                                            >
                                                                <PopoverTrigger asChild>
                                                                    <Button variant="outline" size="sm" className="flex items-center gap-2">
                                                                        <Copy className="h-4 w-4"/>
                                                                        Копировать
                                                                    </Button>
                                                                </PopoverTrigger>
                                                                <PopoverContent className="w-64">
                                                                    <div className="grid gap-4">
                                                                        <div className="space-y-1.5">
                                                                            <h4 className="font-medium leading-none">Копировать на дни</h4>
                                                                            <p className="text-sm text-muted-foreground">
                                                                                Выберите дни для копирования времени
                                                                            </p>
                                                                        </div>
                                                                        <div className="space-y-2">
                                                                            {DAYS_ORDER.filter(d => d !== dayOfWeek).map(d => (
                                                                                <div key={d} className="flex items-center gap-2">
                                                                                    <Checkbox
                                                                                        id={`copy-${d}`}
                                                                                        checked={copyTargetDays.includes(d)}
                                                                                        onCheckedChange={() => toggleCopyTargetDay(d)}
                                                                                    />
                                                                                    <label htmlFor={`copy-${d}`} className="text-sm cursor-pointer">
                                                                                        {DAY_NAMES[d]}
                                                                                    </label>
                                                                                </div>
                                                                            ))}
                                                                        </div>
                                                                        <div className="flex gap-2">
                                                                            <Button
                                                                                size="sm"
                                                                                onClick={copyTimesToDays}
                                                                                disabled={copyTargetDays.length === 0 || updateTimePending}
                                                                            >
                                                                                {updateTimePending ? (
                                                                                    <Loader2 className="h-4 w-4 mr-2 animate-spin"/>
                                                                                ) : (
                                                                                    <Copy className="h-4 w-4 mr-2"/>
                                                                                )}
                                                                                Применить
                                                                            </Button>
                                                                            <Button variant="outline" size="sm" onClick={() => {
                                                                                setCopyFromDay(null)
                                                                                setCopyTargetDays([])
                                                                            }}>
                                                                                Отмена
                                                                            </Button>
                                                                        </div>
                                                                    </div>
                                                                </PopoverContent>
                                                            </Popover>
                                                        )}
                                                        <Popover
                                                            open={popoverOpenForDay === dayOfWeek}
                                                            onOpenChange={(isOpen) => setPopoverOpenForDay(isOpen ? dayOfWeek : null)}
                                                        >
                                                            <PopoverTrigger asChild>
                                                                <Button variant="outline" size="sm"
                                                                        className="flex items-center gap-2">
                                                                    <Plus className="h-4 w-4"/>
                                                                    Добавить время
                                                                </Button>
                                                            </PopoverTrigger>
                                                            <PopoverContent className="w-80">
                                                                <div className="grid gap-4">
                                                                    <div className="space-y-1.5">
                                                                        <h4 className="font-medium leading-none">Добавить время</h4>
                                                                        <p className="text-sm text-muted-foreground">
                                                                            Выберите способ добавления для
                                                                            «{DAY_NAMES[dayOfWeek] ?? "Неизвестный день"}».
                                                                        </p>
                                                                    </div>

                                                                    <Tabs value={timeMode}
                                                                          onValueChange={(value) => setTimeMode(value as "single" | "interval")}>
                                                                        <TabsList className="grid w-full grid-cols-2">
                                                                            <TabsTrigger value="single">Точное время</TabsTrigger>
                                                                            <TabsTrigger value="interval">Интервал</TabsTrigger>
                                                                        </TabsList>

                                                                        <TabsContent value="single" className="pt-4 space-y-4">
                                                                            <div className="flex items-center gap-2">
                                                                                <Label className="text-sm font-medium">Время:</Label>
                                                                                <Input
                                                                                    type="time"
                                                                                    value={newTimeSlot.time}
                                                                                    onChange={(e) => setNewTimeSlot({time: e.target.value})}
                                                                                    className="w-32"
                                                                                />
                                                                            </div>
                                                                        </TabsContent>

                                                                        <TabsContent value="interval" className="pt-4 space-y-4">
                                                                            <div className="grid grid-cols-2 gap-4">
                                                                                <div className="space-y-2">
                                                                                    <Label className="text-sm font-medium">Начало</Label>
                                                                                    <Input
                                                                                        type="time"
                                                                                        value={intervalTimeSlot.startTime}
                                                                                        onChange={(e) => setIntervalTimeSlot((prev) => ({
                                                                                            ...prev,
                                                                                            startTime: e.target.value
                                                                                        }))}
                                                                                    />
                                                                                </div>
                                                                                <div className="space-y-2">
                                                                                    <Label className="text-sm font-medium">Окончание</Label>
                                                                                    <Input
                                                                                        type="time"
                                                                                        value={intervalTimeSlot.endTime}
                                                                                        onChange={(e) => setIntervalTimeSlot((prev) => ({
                                                                                            ...prev,
                                                                                            endTime: e.target.value
                                                                                        }))}
                                                                                    />
                                                                                </div>
                                                                            </div>
                                                                            <div className="space-y-2">
                                                                                <Label className="text-sm font-medium">Интервал (минуты)</Label>
                                                                                <Input
                                                                                    type="number"
                                                                                    value={intervalTimeSlot.intervalMinutes}
                                                                                    onChange={(e) => setIntervalTimeSlot((prev) => ({
                                                                                        ...prev,
                                                                                        intervalMinutes: Number.parseInt(e.target.value) || 0,
                                                                                    }))}
                                                                                />
                                                                            </div>
                                                                        </TabsContent>
                                                                    </Tabs>

                                                                    <div className="flex gap-2">
                                                                        <Button
                                                                            size="sm"
                                                                            onClick={() => addTimeToDay(dayOfWeek)}
                                                                            disabled={updateTimePending}
                                                                        >
                                                                            {updateTimePending ? (
                                                                                <>
                                                                                    <Loader2 className="h-4 w-4 mr-2 animate-spin"/>
                                                                                    Добавление...
                                                                                </>
                                                                            ) : (
                                                                                <>
                                                                                    <Save className="h-4 w-4 mr-2"/>
                                                                                    Добавить
                                                                                </>
                                                                            )}
                                                                        </Button>
                                                                        <Button
                                                                            variant="outline"
                                                                            size="sm"
                                                                            onClick={() => setPopoverOpenForDay(null)}
                                                                        >
                                                                            <X className="h-4 w-4 mr-2"/>
                                                                            Отмена
                                                                        </Button>
                                                                    </div>
                                                                </div>
                                                            </PopoverContent>
                                                        </Popover>
                                                    </div>
                                                </div>

                                                <div
                                                    className="flex flex-wrap items-center gap-2 p-3 border rounded-lg min-h-[52px]">
                                                    {getTimesForDay(dayOfWeek).length ? (
                                                        getTimesForDay(dayOfWeek).map((time) => (
                                                            <Badge
                                                                key={time}
                                                                variant="secondary"
                                                                className="inline-flex items-center gap-x-1 pl-2.5 pr-1 py-0.5 rounded-full"
                                                            >
                                                                <span
                                                                    className="font-mono text-sm leading-none">{time}</span>
                                                                <button
                                                                    onClick={() => removeTimeFromDay(dayOfWeek, time)}
                                                                    disabled={updateTimePending}
                                                                    className="flex-shrink-0 group rounded-full p-0.5 text-muted-foreground/50 hover:bg-destructive/20 hover:text-destructive transition-colors disabled:cursor-not-allowed"
                                                                    aria-label={`Удалить время ${time}`}
                                                                >
                                                                    {updateTimePending ? (
                                                                        <Loader2 className="h-3 w-3 animate-spin"/>
                                                                    ) : (
                                                                        <X className="h-3 w-3 group-hover:text-destructive-foreground"/>
                                                                    )}
                                                                </button>
                                                            </Badge>
                                                        ))
                                                    ) : (
                                                        <p className="text-sm text-muted-foreground">Время не задано</p>
                                                    )}
                                                </div>

                                                {index < DAYS_ORDER.length - 1 && <Separator className="pt-2"/>}
                                            </div>
                                        ))
                                    )}
                                </CardContent>
                            </Card>
                        </div>
                    ) : (
                        <div className="flex items-center justify-center py-12 text-muted-foreground">
                            <Loader2 className="h-5 w-5 mr-2 animate-spin"/>
                            Загрузка данных расписания...
                        </div>
                    )}

                    <DialogFooter className="flex justify-end">
                        <Button className="float-left" variant="outline"
                                onClick={() => handleUpdateMessages(editingSchedule!.id)} disabled={updateTimeMessagesPending}>
                            Обновить время сообщений
                        </Button>
                        <Button variant="outline" onClick={() => setIsEditDialogOpen(false)}>
                            Закрыть
                        </Button>
                    </DialogFooter>
                </DialogContent>
            </Dialog>
        </div>
    )
}
