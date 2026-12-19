import {useMemo, useState} from "react"
import {Button} from "@/components/ui/button"
import {Card, CardContent, CardHeader, CardTitle} from "@/components/ui/card"
import {Badge} from "@/components/ui/badge"
import {Input} from "@/components/ui/input"
import {Select, SelectContent, SelectItem, SelectTrigger, SelectValue} from "@/components/ui/select"
import {Link} from "react-router-dom"
import {BarChart3, Calendar, Edit, ExternalLink, Eye, EyeOff, Filter, Hash, Loader2, Plus, RefreshCw, Search, Settings, User} from "lucide-react"
import {toast} from "sonner"

import {
    useGetApiV1ParseChannel,
    usePostApiV1ParseChannel,
    usePostApiV1ParseChannelIdRefresh,
    usePutApiV1ParseChannelId
} from "@/api/endpoints/parse-channel/parse-channel.ts";
import type {
    CreateParseChannelRequest,
    ParseChannelResponse,
    UpdateParseChannelRequest
} from "@/api/endpoints/tgPosterAPI.schemas.ts";
import {AddParsingSettingsDialog} from "@/components/parse-channel/add-parsing-settings-dialog.tsx";
import {EditParsingSettingsDialog} from "@/components/parse-channel/edit-parsing-settings-dialog.tsx";
import {DeleteParsingSettingDialog} from "@/components/parse-channel/delete-parsing-setting-dialog.tsx";

export function ParseChannelPage() {
    const [isAddDialogOpen, setIsAddDialogOpen] = useState(false)
    const [isEditDialogOpen, setIsEditDialogOpen] = useState(false)
    const [editingSettings, setEditingSettings] = useState<ParseChannelResponse | null>(null)
    const [scheduleFilter, setScheduleFilter] = useState<string>("all")
    const [statusFilter, setStatusFilter] = useState<string>("all")
    const [sessionFilter, setSessionFilter] = useState<string>("all")
    const [channelSearch, setChannelSearch] = useState("")

    const {data, isLoading, error, refetch} = useGetApiV1ParseChannel()
    const settings = data?.items ?? []

    const getSessionLabel = (setting: ParseChannelResponse) =>
        setting.telegramSessionName || setting.telegramSessionPhoneNumber || "Сессия не указана"

    const getChannelUrl = (channel: string | null | undefined) => {
        if (!channel) return null
        return `https://t.me/${channel.replace(/^@/, "")}`
    }

    const uniqueSchedules = useMemo(() => {
        const map = new Map<string, string>()
        for (const s of settings) {
            if (s.scheduleId && s.scheduleName) {
                map.set(s.scheduleId, s.scheduleName)
            }
        }
        return Array.from(map.entries()).map(([id, name]) => ({id, name}))
    }, [settings])

    const uniqueSessions = useMemo(() => {
        const map = new Map<string, string>()
        for (const s of settings) {
            if (s.telegramSessionId) {
                map.set(s.telegramSessionId, getSessionLabel(s))
            }
        }
        return Array.from(map.entries()).map(([id, name]) => ({id, name}))
    }, [settings])

    const filteredSettings = useMemo(() => {
        return settings.filter((s) => {
            if (scheduleFilter !== "all" && s.scheduleId !== scheduleFilter) return false
            if (statusFilter === "active" && !s.isActive) return false
            if (statusFilter === "inactive" && s.isActive) return false
            if (sessionFilter !== "all" && s.telegramSessionId !== sessionFilter) return false
            if (channelSearch && !s.channel?.toLowerCase().includes(channelSearch.toLowerCase())) return false
            return true
        })
    }, [settings, scheduleFilter, statusFilter, sessionFilter, channelSearch])

    const createMutation = usePostApiV1ParseChannel({
        mutation: {
            onSuccess: (data) => {
                toast.success("Настройка создана", {
                    description: `Настройка парсинга создана с ID: ${data.id}`,
                })
                refetch()
                setIsAddDialogOpen(false)
            },
            onError: (error) => {
                toast.error("Ошибка создания", {description: error.title || "Не удалось создать настройку парсинга"})
            },
        },
    })

    const updateMutation = usePutApiV1ParseChannelId({
        mutation: {
            onSuccess: () => {
                toast.success("Настройка обновлена", {
                    description: "Настройка парсинга успешно обновлена",
                })
                refetch()
                setIsEditDialogOpen(false)
                setEditingSettings(null)
            },
            onError: (error) => {
                toast.error("Ошибка обновления", {description: error.title ||"Не удалось обновить настройку парсинга"})
            },
        },
    })

    const refreshMutation = usePostApiV1ParseChannelIdRefresh({
        mutation: {
            onSuccess: () => {
                toast.success("Информация обновлена")
                refetch()
            },
            onError: (error) => {
                toast.error("Ошибка обновления", {description: error.title || "Не удалось обновить информацию о канале"})
            },
        },
    })

    const handleAddSettings = (newSettings: CreateParseChannelRequest) => {
        createMutation.mutate({data: newSettings})
    }

    const handleEditSettings = (updatedSettings: UpdateParseChannelRequest) => {
        if (editingSettings) {
            updateMutation.mutate({
                id: editingSettings.id,
                data: updatedSettings,
            })
        }
    }

    const openEditDialog = (settings: ParseChannelResponse) => {
        setEditingSettings(settings)
        setIsEditDialogOpen(true)
    }

    const getStatusBadge = (status: string | null, isActive: boolean) => {
        if (!isActive) {
            return <Badge variant="secondary">Неактивен</Badge>
        }

        switch (status) {
            case "active":
                return (
                    <Badge variant="default" className="bg-green-500">
                        Активен
                    </Badge>
                )
            case "paused":
                return <Badge variant="secondary">Приостановлен</Badge>
            default:
                return <Badge variant="outline">{status || "Неизвестно"}</Badge>
        }
    }

    if (isLoading) {
        return (
            <div className="container mx-auto p-6 max-w-6xl">
                <div className="flex items-center justify-center py-12">
                    <Loader2 className="h-8 w-8 animate-spin"/>
                    <span className="ml-2">Загрузка настроек парсинга...</span>
                </div>
            </div>
        )
    }

    if (error) {
        return (
            <div className="container mx-auto p-6 max-w-6xl">
                <div className="text-center py-12">
                    <p className="text-red-500 mb-4">Ошибка загрузки настроек парсинга</p>
                    <p className="text-sm text-muted-foreground mb-4">{error?.title || "Произошла неизвестная ошибка"}</p>
                    <Button onClick={() => refetch()} className="mt-4">
                        Попробовать снова
                    </Button>
                </div>
            </div>
        )
    }

    return (
        <div className="container mx-auto p-6 max-w-6xl">
            <div className="flex items-center justify-between mb-8">
                <div>
                    <h1 className="text-3xl font-bold">Настройки парсинга</h1>
                    <p className="text-muted-foreground mt-2">
                        Управляйте настройками парсинга каналов и расписаниями публикаций
                    </p>
                </div>
                <div className="flex items-center gap-2">
                    <Button variant="outline" className="gap-2" asChild>
                        <Link to="/parse-channel/stats">
                            <BarChart3 className="h-4 w-4"/>
                            Статистика
                        </Link>
                    </Button>
                    <Button onClick={() => setIsAddDialogOpen(true)} className="gap-2">
                        <Plus className="h-4 w-4"/>
                        Добавить настройку
                    </Button>
                </div>
            </div>

            {settings.length > 0 && (
                <Card className="mb-6">
                    <CardContent className="pt-6">
                        <div className="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-4 gap-4">
                            <div>
                                <Select value={scheduleFilter} onValueChange={setScheduleFilter}>
                                    <SelectTrigger>
                                        <SelectValue placeholder="Все расписания"/>
                                    </SelectTrigger>
                                    <SelectContent>
                                        <SelectItem value="all">Все расписания</SelectItem>
                                        {uniqueSchedules.map((s) => (
                                            <SelectItem key={s.id} value={s.id}>{s.name}</SelectItem>
                                        ))}
                                    </SelectContent>
                                </Select>
                            </div>
                            <div>
                                <Select value={statusFilter} onValueChange={setStatusFilter}>
                                    <SelectTrigger>
                                        <SelectValue placeholder="Все статусы"/>
                                    </SelectTrigger>
                                    <SelectContent>
                                        <SelectItem value="all">Все статусы</SelectItem>
                                        <SelectItem value="active">Активные</SelectItem>
                                        <SelectItem value="inactive">Неактивные</SelectItem>
                                    </SelectContent>
                                </Select>
                            </div>
                            <div>
                                <Select value={sessionFilter} onValueChange={setSessionFilter}>
                                    <SelectTrigger>
                                        <SelectValue placeholder="Все сессии"/>
                                    </SelectTrigger>
                                    <SelectContent>
                                        <SelectItem value="all">Все сессии</SelectItem>
                                        {uniqueSessions.map((s) => (
                                            <SelectItem key={s.id} value={s.id}>{s.name}</SelectItem>
                                        ))}
                                    </SelectContent>
                                </Select>
                            </div>
                            <div className="relative">
                                <Search className="absolute left-3 top-1/2 -translate-y-1/2 h-4 w-4 text-muted-foreground"/>
                                <Input
                                    placeholder="Поиск по каналу..."
                                    value={channelSearch}
                                    onChange={(e) => setChannelSearch(e.target.value)}
                                    className="pl-9"
                                />
                            </div>
                        </div>
                    </CardContent>
                </Card>
            )}

            <div className="grid gap-6">
                {filteredSettings.length === 0 && settings.length === 0 ? (
                    <Card className="text-center py-12">
                        <CardContent>
                            <Settings className="h-12 w-12 mx-auto text-muted-foreground mb-4"/>
                            <h3 className="text-lg font-semibold mb-2">Нет настроек парсинга</h3>
                            <p className="text-muted-foreground mb-4">Создайте первую настройку для начала парсинга
                                каналов</p>
                            <Button onClick={() => setIsAddDialogOpen(true)} className="gap-2">
                                <Plus className="h-4 w-4"/>
                                Добавить настройку
                            </Button>
                        </CardContent>
                    </Card>
                ) : filteredSettings.length === 0 ? (
                    <Card className="text-center py-12">
                        <CardContent>
                            <Filter className="h-12 w-12 mx-auto text-muted-foreground mb-4"/>
                            <h3 className="text-lg font-semibold mb-2">Ничего не найдено</h3>
                            <p className="text-muted-foreground mb-4">Попробуйте изменить параметры фильтрации</p>
                        </CardContent>
                    </Card>
                ) : (
                    filteredSettings.map((setting) => (
                        <Card key={setting.id} className="relative hover:shadow-md transition-shadow">
                            <div className="absolute top-2 right-2">
                                <DeleteParsingSettingDialog setting={setting} refetch={refetch}/>
                            </div>

                            <CardHeader>
                                <div className="flex items-center justify-between">
                                    <div className="flex items-center gap-3">
                                        {getChannelUrl(setting.channel) ? (
                                            <a
                                                href={getChannelUrl(setting.channel)!}
                                                target="_blank"
                                                rel="noopener noreferrer"
                                                className="inline-flex items-center gap-1.5 group"
                                                title="Перейти на канал"
                                            >
                                                <CardTitle className="text-xl group-hover:text-primary group-hover:underline transition-colors">
                                                    {setting.channel}
                                                </CardTitle>
                                                <ExternalLink className="h-4 w-4 text-muted-foreground group-hover:text-primary transition-colors"/>
                                            </a>
                                        ) : (
                                            <CardTitle className="text-xl">Канал не указан</CardTitle>
                                        )}
                                        {getStatusBadge(setting.status, setting.isActive)}
                                        {setting.skipAds === false && (
                                            <Badge variant="outline" className="text-orange-500">
                                                реклама не фильтруется
                                            </Badge>
                                        )}
                                        {setting.useAiForPosts && (
                                            <Badge variant="secondary">AI</Badge>
                                        )}
                                    </div>
                                    <div className="flex items-center gap-2">
                                        <Button
                                            variant="outline"
                                            size="sm"
                                            onClick={() => refreshMutation.mutate({id: setting.id})}
                                            disabled={refreshMutation.isPending}
                                            className="gap-1"
                                        >
                                            <RefreshCw className={`h-3 w-3 ${refreshMutation.isPending ? "animate-spin" : ""}`}/>
                                            Обновить
                                        </Button>
                                        <Button variant="outline" size="sm" onClick={() => openEditDialog(setting)}
                                                className="gap-1">
                                            <Edit className="h-3 w-3"/>
                                            Редактировать
                                        </Button>
                                    </div>
                                </div>
                                <p className="text-sm text-muted-foreground mt-1">
                                    <Calendar className="inline h-3.5 w-3.5 mr-1"/>
                                    Расписание: {setting.scheduleName}
                                </p>
                                <p className="text-sm text-muted-foreground mt-1">
                                    <User className="inline h-3.5 w-3.5 mr-1"/>
                                    Сессия: {getSessionLabel(setting)}
                                </p>
                            </CardHeader>

                            <CardContent className="space-y-4">
                                <div className="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-4 gap-4">
                                    <div className="flex items-center gap-2">
                                        {setting.deleteText ? (
                                            <EyeOff className="h-4 w-4 text-red-500"/>
                                        ) : (
                                            <Eye className="h-4 w-4 text-green-500"/>
                                        )}
                                        <span
                                            className="text-sm">{setting.deleteText ? "Без текста" : "С текстом"}</span>
                                    </div>

                                    <div className="flex items-center gap-2">
                                        {setting.deleteMedia ? (
                                            <EyeOff className="h-4 w-4 text-red-500"/>
                                        ) : (
                                            <Eye className="h-4 w-4 text-green-500"/>
                                        )}
                                        <span className="text-sm">{setting.deleteMedia ? "Без медиа" : "С медиа"}</span>
                                    </div>

                                    <div className="flex items-center gap-2">
                                        <Settings className="h-4 w-4 text-blue-500"/>
                                        <span className="text-sm">
                                        {setting.needVerifiedPosts ? "Требует подтверждения" : "Автопубликация"}
                                    </span>
                                    </div>

                                    {setting.avoidWords && setting.avoidWords.length > 0 && (
                                        <div className="flex items-center gap-2">
                                            <Filter className="h-4 w-4 text-orange-500"/>
                                            <span className="text-sm">Фильтры: {setting.avoidWords.length}</span>
                                        </div>
                                    )}
                                </div>

                                <div className="flex items-center gap-6">
                                    <div className="flex items-center gap-2">
                                        <Hash className="h-4 w-4 text-purple-500"/>
                                        <span className="text-sm">
                                            Спаршено: <span className="font-medium">{setting.parsedMessagesCount ?? 0}</span>
                                            {setting.totalMessagesCount != null && (
                                                <span className="text-muted-foreground"> / {setting.totalMessagesCount}</span>
                                            )}
                                        </span>
                                    </div>
                                </div>

                                {setting.avoidWords && setting.avoidWords.length > 0 && (
                                    <div>
                                        <p className="text-sm font-medium mb-2">Исключаемые слова:</p>
                                        <div className="flex flex-wrap gap-1">
                                            {setting.avoidWords.map((word, index) => (
                                                <Badge key={index} variant="outline" className="text-xs">
                                                    {word}
                                                </Badge>
                                            ))}
                                        </div>
                                    </div>
                                )}

                                {(setting.dateFrom || setting.dateTo) && (
                                    <div className="text-sm text-muted-foreground">
                                        <span className="font-medium">Период парсинга: </span>
                                        {setting.dateFrom &&
                                            <span>с {new Date(setting.dateFrom).toLocaleDateString("ru-RU")}</span>}
                                        {setting.dateFrom && setting.dateTo && <span> </span>}
                                        {setting.dateTo &&
                                            <span>до {new Date(setting.dateTo).toLocaleDateString("ru-RU")}</span>}
                                    </div>
                                )}

                                {setting.lastParseDate && (
                                    <div className="text-sm text-muted-foreground">
                                        <span className="font-medium">Последний парсинг: </span>
                                        <span>{new Date(setting.lastParseDate).toLocaleString("ru-RU")}</span>
                                    </div>
                                )}
                            </CardContent>
                        </Card>
                    ))
                )}
            </div>

            <AddParsingSettingsDialog
                open={isAddDialogOpen}
                onOpenChange={setIsAddDialogOpen}
                onSubmit={handleAddSettings}
                isLoading={createMutation.isPending}
            />

            {editingSettings && (
                <EditParsingSettingsDialog
                    open={isEditDialogOpen}
                    onOpenChange={setIsEditDialogOpen}
                    onSubmit={handleEditSettings}
                    initialData={editingSettings}
                    isLoading={updateMutation.isPending}
                />
            )}
        </div>
    )
}
