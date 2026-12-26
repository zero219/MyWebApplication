using Common.Redis;
using Entity.Models.Seckill;
using Dal.Interfaces;
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Entity.Dtos.SeckillVoucherDto;
using Bll.Interfaces;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;

namespace Bll
{
    public class SeckillVoucherService : BaseService<SeckillVoucher>, ISeckillVoucherService
    {

        private readonly ISeckillVoucherManager _seckillVoucherManager;

        private readonly IVoucherOrderManager _voucherOrderManager;

        private readonly IRedisCacheManager _redisCacheManager;

        private readonly ILogger<SeckillVoucherService> _logger;

        /// <summary>
        /// 订单消息所在的 Stream
        /// </summary>
        private const string OrderStream = "stream_orders";

        /// <summary>
        /// 消费者组
        /// </summary>
        private const string OrderGroup = "OrdersGroup";

        /// <summary>
        /// 消费者名称
        /// </summary>
        private const string OrderConsumer = "OrderConsumer";

        /// <summary>
        /// 单次拉取的消息条数
        /// </summary>
        private const int BatchSize = 10;

        public SeckillVoucherService(ISeckillVoucherManager seckillVoucherManager,
            IVoucherOrderManager voucherOrderManager,
            IRedisCacheManager redisCacheManager,
            ILogger<SeckillVoucherService> logger) : base(seckillVoucherManager)
        {
            _seckillVoucherManager = seckillVoucherManager;
            _voucherOrderManager = voucherOrderManager;
            _redisCacheManager = redisCacheManager;
            _logger = logger;
        }

        #region BackgroundServiceStart启动时执行的方法

        /// <summary>
        /// 确保消费者组存在
        /// </summary>
        /// <remarks>
        /// 这里不能靠判断 Stream 键是否存在来决定是否建组:Stream 存在但消费者组不存在时
        /// (例如组被删除),跳过建组会导致后续 XREADGROUP 一直报 NOGROUP。
        /// 所以每次启动都尝试建组,并容忍 BUSYGROUP(组已存在)。
        /// </remarks>
        private async Task EnsureConsumerGroupAsync()
        {
            try
            {
                // MKSTREAM:流不存在时一并创建,否则 XGROUP CREATE 会报 key 不存在
                await _redisCacheManager.ExecuteAsync("XGROUP", new object[]
                {
                    "CREATE",
                    string.Format("{0}:{1}", CacheKeys.REDIS_DATA_KEY, OrderStream),
                    OrderGroup,
                    "0-0",
                    "MKSTREAM"
                });

                _logger?.LogInformation("秒杀订单消费者组已创建: {Group}", OrderGroup);
            }
            catch (RedisServerException ex) when (ex.Message.Contains("BUSYGROUP"))
            {
                // 组已存在,属于正常情况
                _logger?.LogDebug("秒杀订单消费者组已存在: {Group}", OrderGroup);
            }
            catch (Exception ex)
            {
                // 建组失败不能向上抛:本方法在消费循环外,抛出会让后台服务直接退出。
                // 这里只记日志,后续读取若因 NOGROUP 失败,会由消费循环内的 catch 记录并重试。
                _logger?.LogError(ex, "创建秒杀订单消费者组失败,稍后由消费循环重试");
            }
        }

        /// <summary>
        /// 消费 Stream 中的秒杀订单消息,异步落库
        /// </summary>
        /// <param name="stoppingToken"></param>
        public async Task TaskWorkAsync(CancellationToken stoppingToken)
        {
            await EnsureConsumerGroupAsync();

            // redis队列异步创建订单
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    // 优先处理本消费者名下尚未 ACK 的遗留消息(position = "0"),
                    // 没有遗留消息时再取新消息(position = ">")。
                    // 只用 ">" 会让进程重启前已投递但未 ACK 的消息永远滞留在 PEL 中。
                    var streamEntries = _redisCacheManager.StreamReadGroup(OrderStream, OrderGroup, OrderConsumer, "0", BatchSize);
                    if (streamEntries == null || streamEntries.Length == 0)
                    {
                        streamEntries = _redisCacheManager.StreamReadGroup(OrderStream, OrderGroup, OrderConsumer, ">", BatchSize);
                    }

                    if (streamEntries == null || streamEntries.Length == 0)
                    {
                        // 没有消息,稍等再拉,避免空转占用 CPU
                        await Task.Delay(500, stoppingToken);
                        continue;
                    }

                    var acknowledged = 0;
                    foreach (var streamEntry in streamEntries)
                    {
                        if (stoppingToken.IsCancellationRequested)
                        {
                            break;
                        }

                        // 单条消息处理失败不能中断整个消费循环,
                        // 消息不 ACK,留在 PEL 中等待下一轮重投
                        try
                        {
                            if (await HandleOrderEntryAsync(streamEntry))
                            {
                                acknowledged++;
                            }
                        }
                        catch (Exception ex)
                        {
                            _logger?.LogError(ex, "处理秒杀订单消息失败,消息将重投,MessageId={MessageId}", streamEntry.Id);
                        }
                    }

                    // 有消息处理失败时退避,否则遗留消息会被反复立即重试形成空转
                    if (acknowledged < streamEntries.Length)
                    {
                        await Task.Delay(1000, stoppingToken);
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    // 正常停止
                    break;
                }
                catch (Exception ex)
                {
                    // 关键:这里绝对不能向外抛异常。
                    // BackgroundService 的 ExecuteAsync 一旦抛出未处理异常,后台服务会整体退出,
                    // 队列将无人消费,已抢到券的用户永远拿不到订单。
                    _logger?.LogError(ex, "消费秒杀订单队列异常,稍后重试");

                    try
                    {
                        await Task.Delay(1000, stoppingToken);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                }
            }

            _logger?.LogInformation("秒杀订单消费任务已停止");
        }

        /// <summary>
        /// 处理单条订单消息
        /// </summary>
        /// <param name="streamEntry"></param>
        /// <returns>true 表示消息已确认(ACK);false 表示未确认,等待重投</returns>
        private async Task<bool> HandleOrderEntryAsync(StreamEntry streamEntry)
        {
            // 按字段名取值。
            // 原写法用 string.Join 拼 NameValueEntry,其 ToString() 形如 "userId: 123",
            // 得到的是 "{userId: 123,voucherId: 9,id: 77}" 这种非标准 JSON,
            // 虽然 Newtonsoft 恰好能解析,但强依赖字段顺序与格式,一旦 Lua 脚本调整字段就会静默出错。
            // 这里用字典承载,重复字段名以最后一次出现为准(XADD 允许重复 field,ToDictionary 会直接抛异常)。
            var fields = new Dictionary<string, string>();
            foreach (var nameValue in streamEntry.Values)
            {
                fields[(string)nameValue.Name] = (string)nameValue.Value;
            }

            if (!fields.TryGetValue("userId", out var userIdStr) ||
                !fields.TryGetValue("voucherId", out var voucherIdStr) ||
                !fields.TryGetValue("id", out var orderIdStr) ||
                !long.TryParse(userIdStr, out var userId) ||
                !long.TryParse(voucherIdStr, out var voucherId) ||
                !long.TryParse(orderIdStr, out var orderId))
            {
                // 消息格式不合法,重试也不会成功,只能确认并丢弃,否则会死循环占用 PEL
                _logger?.LogError("秒杀订单消息字段不合法,已丢弃,MessageId={MessageId}", streamEntry.Id);
                Acknowledge(streamEntry);
                return true;
            }

            // 幂等校验:同一用户对同一张券只允许一张订单
            var exists = _voucherOrderManager
                .GetByWhere(x => x.UserId == userId && x.VoucherId == voucherId)
                .Any();

            if (exists)
            {
                // 重复下单:必须 ACK。
                // 原代码直接 continue 不 ACK,消息会永久滞留在 PEL 中,
                // 每次读取历史消息都会把它再捞出来,形成死循环。
                _logger?.LogInformation("订单已存在,跳过,UserId={UserId},VoucherId={VoucherId}", userId, voucherId);
                Acknowledge(streamEntry);
                return true;
            }

            var seckillVoucher = await _seckillVoucherManager.GetByWhereFirstOrDefaultAsync(x => x.VoucherId == voucherId);

            if (seckillVoucher == null)
            {
                // 券不存在,重试也不会成功,确认并丢弃
                _logger?.LogError("秒杀优惠券不存在,消息已丢弃,VoucherId={VoucherId},MessageId={MessageId}", voucherId, streamEntry.Id);
                Acknowledge(streamEntry);
                return true;
            }

            // 创建事务:减库存 + 建订单
            await _seckillVoucherManager.TransactionDoAsync(seckillVoucher, async (voucher) =>
            {
                // 减库存
                voucher.Stock = voucher.Stock - 1;
                _seckillVoucherManager.Update(voucher);

                var now = DateTime.Now;
                var voucherOrder = new VoucherOrder
                {
                    Id = orderId,
                    UserId = userId,
                    VoucherId = voucherId,
                    PayType = 3,
                    Status = 2,
                    CreateTime = now,
                    PayTime = now,
                    UseTime = now,
                    RefundTime = now,
                    UpdateTime = now
                };
                // 创建订单
                await _voucherOrderManager.CreateAsync(voucherOrder);

                return voucher;
            });

            // 订单落库成功后才确认消息,保证至少一次投递
            _logger?.LogInformation("秒杀订单创建成功,OrderId={OrderId},UserId={UserId}", orderId, userId);
            Acknowledge(streamEntry);
            return true;
        }

        /// <summary>
        /// 确认消息
        /// </summary>
        /// <param name="streamEntry"></param>
        /// <remarks>
        /// XACK 的第二个参数是消费者组名,不是消费者名。
        /// 原代码传的是消费者名 OrderConsumer,会导致 ACK 无效,消息永远滞留在 PEL 中。
        /// </remarks>
        private void Acknowledge(StreamEntry streamEntry)
        {
            _redisCacheManager.StreamAcknowledge(OrderStream, OrderGroup, streamEntry.Id.ToString());
        }

        #endregion

        /// <summary>
        /// 秒杀抢优惠券
        /// </summary>
        /// <param name="voucherId"></param>
        /// <param name="userId"></param>
        /// <returns></returns>
        /// <exception cref="Exception"></exception>
        public async Task<string> SeckillVoucherAsync(long voucherId, long userId)
        {
            var seckillVoucher = await _seckillVoucherManager.GetByWhereFirstOrDefaultAsync(x => x.VoucherId == voucherId);
            if (seckillVoucher == null)
            {
                return "没有优惠券";
            }
            var nowTime = DateTime.Now;
            if (seckillVoucher.BeginTime > nowTime)
            {
                return "秒杀没有开始";
            }
            if (seckillVoucher.EndTime < nowTime)
            {
                return "秒杀结束";
            }
            if (seckillVoucher.Stock < 1)
            {
                return "库存不足";
            }
            var guid = Guid.NewGuid().ToString();
            var key = string.Format("{0}:{1}:{2}", CacheKeys.LOCK_KEY, "order", userId);
            // 获取线程id
            var threadId = string.Format("{0}-{1}", guid, Thread.CurrentThread.ManagedThreadId.ToString());
            // 加锁
            var lockStr = _redisCacheManager.StrSetNx(key, threadId, new TimeSpan(0, 1, 0, 0));
            // 加锁失败
            if (!lockStr)
            {
                return "不允许重复下单";
            }
            try
            {
                var voucherOrder = new VoucherOrder();
                // 创建事务
                _seckillVoucherManager.TransactionDo(seckillVoucher, (seckillVoucher) =>
                {
                    // 减库存
                    seckillVoucher.Stock = seckillVoucher.Stock - 1;
                    _seckillVoucherManager.Update(seckillVoucher);
                    _seckillVoucherManager.Save();

                    voucherOrder.Id = _redisCacheManager.NextId("order");
                    voucherOrder.UserId = userId;
                    voucherOrder.VoucherId = voucherId;
                    voucherOrder.PayType = 3;
                    voucherOrder.Status = 2;
                    voucherOrder.CreateTime = DateTime.Now;
                    voucherOrder.PayTime = DateTime.Now;
                    voucherOrder.UseTime = DateTime.Now;
                    voucherOrder.RefundTime = DateTime.Now;
                    voucherOrder.UpdateTime = DateTime.Now;
                    // 创建订单
                    _voucherOrderManager.Create(voucherOrder);
                    _voucherOrderManager.Save();

                    return seckillVoucher;
                });
                return "保存成功";
            }
            catch (Exception ex)
            {
                throw new Exception(ex.Message);
            }
            finally
            {
                // 解决Redis分布式锁误删问题
                var threadIdValue = _redisCacheManager.StrGet(key);
                string nowThreadId = string.Format("{0}-{1}", guid, Thread.CurrentThread.ManagedThreadId.ToString());
                // 判断标示是否一致
                if (nowThreadId.Equals(threadIdValue))
                {
                    // 释放锁
                    await _redisCacheManager.DeleteAsync(key);
                }
            }
        }

        /// <summary>
        /// 优化后
        /// </summary>
        /// <param name="voucherId"></param>
        /// <param name="userId"></param>
        /// <returns></returns>
        /// <exception cref="Exception"></exception>
        public async Task<string> SeckillVouchersAsync(long voucherId, long userId)
        {
            var seckillVoucher = await _seckillVoucherManager.GetByWhereFirstOrDefaultAsync(x => x.VoucherId == voucherId);
            if (seckillVoucher == null)
            {
                return "没有优惠券";
            }
            var nowTime = DateTime.Now;
            if (seckillVoucher.BeginTime > nowTime)
            {
                return "秒杀没有开始";
            }
            if (seckillVoucher.EndTime < nowTime)
            {
                return "秒杀结束";
            }
            if (seckillVoucher.Stock < 1)
            {
                return "库存不足";
            }
            var guid = Guid.NewGuid().ToString();
            var key = string.Format("{0}:{1}:{2}", CacheKeys.LOCK_KEY, "order", userId);
            // 获取线程id
            var threadId = string.Format("{0}-{1}", guid, Thread.CurrentThread.ManagedThreadId.ToString());
            // 加锁
            var lockStr = _redisCacheManager.StrSetNx(key, threadId, new TimeSpan(0, 1, 0, 0));
            // 加锁失败
            if (!lockStr)
            {
                return "不允许重复下单";
            }
            try
            {
                var voucherOrder = new VoucherOrder();
                // 创建事务
                _seckillVoucherManager.TransactionDo(seckillVoucher, (seckillVoucher) =>
                {
                    // 减库存
                    seckillVoucher.Stock = seckillVoucher.Stock - 1;
                    _seckillVoucherManager.Update(seckillVoucher);
                    _seckillVoucherManager.Save();

                    voucherOrder.Id = _redisCacheManager.NextId("order");
                    voucherOrder.UserId = userId;
                    voucherOrder.VoucherId = voucherId;
                    voucherOrder.PayType = 3;
                    voucherOrder.Status = 2;
                    voucherOrder.CreateTime = DateTime.Now;
                    voucherOrder.PayTime = DateTime.Now;
                    voucherOrder.UseTime = DateTime.Now;
                    voucherOrder.RefundTime = DateTime.Now;
                    voucherOrder.UpdateTime = DateTime.Now;
                    // 创建订单
                    _voucherOrderManager.Create(voucherOrder);
                    _voucherOrderManager.Save();

                    return seckillVoucher;
                });
                return "保存成功";
            }
            catch (Exception ex)
            {
                throw new Exception(ex.Message);
            }
            finally
            {
                // 解决Redis分布式锁误删问题,lua脚本保证原子性
                string nowThreadId = string.Format("{0}-{1}", guid, Thread.CurrentThread.ManagedThreadId.ToString());
                string strLua = @"if (redis.call('GET', @key) == @argv) then 
                                    return redis.call('DEL', @key)
                                 end
                                 return 0";
                _redisCacheManager.LuaScripts(strLua, new { key = string.Format("{0}:{1}", CacheKeys.REDIS_DATA_KEY, key), argv = nowThreadId });
            }
        }

        /// <summary>
        /// 用redis队列优化后
        /// </summary>
        /// <param name="voucherId"></param>
        /// <param name="userId"></param>
        /// <returns></returns>
        public async Task<string> SeckillVoucherStreamAsync(long voucherId, long userId)
        {
            var seckillVoucher = await _seckillVoucherManager.GetByWhereFirstOrDefaultAsync(x => x.VoucherId == voucherId);
            if (seckillVoucher == null)
            {
                return "没有优惠券";
            }
            var nowTime = DateTime.Now;
            if (seckillVoucher.BeginTime > nowTime)
            {
                return "秒杀没有开始";
            }
            if (seckillVoucher.EndTime < nowTime)
            {
                return "秒杀结束";
            }
            var orderId = _redisCacheManager.NextId("order");
            // 秒杀优惠券，将库存存到redis中秒杀
            var strLua = @"
               local voucherId = @voucherId
               local userId = @userId
               local orderId = @orderId
               local stockKey = 'MyRedis:seckill:stock:'..voucherId
               local orderKey = 'MyRedis:seckill:order:'..voucherId
               if(tonumber(redis.call('get', stockKey)) <= 0) then
                 return 1
               end
               if(redis.call('sismember', orderKey, userId) == 1) then
                 return 2
               end
               redis.call('incrby', stockKey, -1)
               redis.call('sadd', orderKey, userId)
               redis.call('xadd', 'MyRedis:stream_orders', '*', 'userId', userId, 'voucherId', voucherId, 'id', orderId)
               return 0";
            // 执行lua脚本
            var luaResult = _redisCacheManager.LuaScripts(strLua, new { voucherId = voucherId, userId = userId, orderId = orderId });
            if (long.Parse(luaResult.ToString()) != 0)
            {
                return "库存不足或者重复购买了";
            }
            return orderId.ToString();
        }

    }
}
